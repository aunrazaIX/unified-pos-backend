using System.Text.Json;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Validation;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    private async Task<Organization> DiscountOrganizationAsync(Guid organizationId, CancellationToken ct)
    {
        if (!Platform) throw PosException.Forbidden();
        await OrganizationScopeAsync(organizationId, ct);
        if (await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, ct, false) == null)
            throw new PosException(401, "Session expired or revoked.");
        return await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing();
    }
    private async Task<DiscountConfiguration> FindDiscountAsync(Guid organizationId, Guid id, CancellationToken ct) =>
        await Repository.FindAsync<DiscountConfiguration>(x => x.Id == id && x.OrganizationId == organizationId, ct) ?? throw PosException.Missing();
    private Task<DiscountExclusionPolicy?> FindDiscountPolicyAsync(Guid organizationId, CancellationToken ct) =>
        Repository.FindAsync<DiscountExclusionPolicy>(x => x.OrganizationId == organizationId, ct);
    private static ConfigurationInput ReadDiscountConfiguration(string json) => JsonSerializer.Deserialize<ConfigurationInput>(json, JsonOptions)
        ?? throw new InvalidOperationException("Stored discount configuration is invalid.");
    private static Guid[] ReadPolicyProducts(DiscountExclusionPolicy? policy) => policy == null ? [] : JsonSerializer.Deserialize<Guid[]>(policy.ProductIdsJson, JsonOptions)
        ?? throw new InvalidOperationException("Stored discount policy is invalid.");
    private static long NextDiscountRevision(long revision) => revision == long.MaxValue ? throw PosException.Conflict("Revision limit reached.") : revision + 1;

    // PlatformAdmin manages; Owner/Admin and the selected-store Manager read the summary directory only (no configuration bodies).
    public async Task<ResponseMessage> DiscountsAsync(Guid organizationId, Pagination page, CancellationToken ct)
    {
        if (Platform) await DiscountOrganizationAsync(organizationId, ct);
        else
        {
            if (request.Role is not (UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
            await OrganizationScopeAsync(organizationId, ct);
            if (request.Role == UserRole.Manager) await StoreScopeAsync(organizationId, await SelectedStoreAsync(ct), false, ct);
        }
        return ResponseMessage.Ok(await Repository.DiscountDirectoryAsync(organizationId, page, ct));
    }
    public async Task<ResponseMessage> DiscountAsync(Guid organizationId, Guid id, CancellationToken ct)
    {
        await DiscountOrganizationAsync(organizationId, ct);
        return ResponseMessage.Ok(await DiscountViewAsync(await FindDiscountAsync(organizationId, id, ct), ct));
    }
    public async Task<ResponseMessage> SaveDiscountAsync(Guid organizationId, Guid? id, ConfigurationInput model, long expectedRevision, string key, CancellationToken ct)
    {
        await DiscountOrganizationAsync(organizationId, ct);
        return await MutateAsync("Alpha.Discount.Save", key, new { organizationId, id, model, expectedRevision }, async () =>
        {
            var organization = await DiscountOrganizationAsync(organizationId, ct);
            var value = DiscountValidation.Normalize(model, organization.Currency);
            var row = id.HasValue ? await FindDiscountAsync(organizationId, id.Value, ct) : new DiscountConfiguration { OrganizationId = organizationId };
            if (expectedRevision != (id.HasValue ? row.Revision : 0)) throw PosException.Conflict("Discount revision changed. Reload before saving.");
            if (row.State == "archived") throw PosException.Conflict("Archived discounts are immutable.");
            var policy = await FindDiscountPolicyAsync(organizationId, ct);
            var references = DiscountTargeting.References(organizationId, value);
            var catalog = await DiscountCatalogAsync(organizationId, references, ct);
            var errors = DiscountTargeting.ReferenceErrors(value, catalog, ReadPolicyProducts(policy).ToHashSet());
            if (errors.Count > 0) throw new FieldValidationException(errors);
            var coupon = value.Application.Coupon;
            if (coupon != null && await Repository.AnyAsync<DiscountConfiguration>(x => x.OrganizationId == organizationId && x.Coupon == coupon && x.Id != row.Id, ct))
                throw DiscountValidation.Error("application.coupon", "Coupon is already reserved by another discount in this organization.");
            row.Name = value.Name; row.Currency = organization.Currency; row.Type = DiscountValidation.TypeOf(value.Benefit);
            // Editing an active discount takes it out of execution until it is re-activated.
            row.State = "draft"; row.Coupon = coupon;
            row.ConfigurationJson = JsonSerializer.Serialize(value, JsonOptions);
            if (row.ConfigurationJson.Length > 65536) throw DiscountValidation.Error("configuration", "Configuration exceeds 65536 characters.");
            if (id.HasValue) row.Revision = NextDiscountRevision(row.Revision); else Repository.Add(row);
            row.ModifiedOn = DateTime.UtcNow;
            await ReplaceDiscountReferencesAsync(organizationId, row.Id, null, references, ct);
            AddDiscountVersion(row);
            AuditOrganization(organizationId, id.HasValue ? "Alpha.Discount.Updated" : "Alpha.Discount.Created", row.Id);
            return BuildDiscountView(row, value, policy, errors);
        }, ct);
    }
    public async Task<ResponseMessage> DiscountLifecycleAsync(Guid organizationId, Guid id, LifecycleInput model, string key, CancellationToken ct)
    {
        await DiscountOrganizationAsync(organizationId, ct);
        return await MutateAsync("Alpha.Discount.Lifecycle", key, new { organizationId, id, model }, async () =>
        {
            await DiscountOrganizationAsync(organizationId, ct);
            if (model.State is not ("draft" or "configured" or DiscountEngine.ActiveState or "paused" or "archived")) throw DiscountValidation.Error("state", "Choose draft, configured, active, paused or archived. Only active discounts execute at checkout.");
            var row = await FindDiscountAsync(organizationId, id, ct);
            if (model.ExpectedRevision != row.Revision) throw PosException.Conflict("Discount revision changed. Reload before changing lifecycle.");
            if (row.State == "archived" || row.State == model.State || (model.State == "paused" && row.State is not ("configured" or DiscountEngine.ActiveState))
                || (model.State == DiscountEngine.ActiveState && row.State is not ("configured" or "paused")))
                throw PosException.Conflict("Lifecycle transition is not permitted.");
            if (model.State == DiscountEngine.ActiveState)
            {
                var current = await DiscountViewAsync(row, ct);
                var unsupported = DiscountEngine.UnsupportedFeatures(current.Configuration);
                if (!current.Readiness.ConfigurationReady || unsupported.Count > 0)
                    throw PosException.Conflict("Only ready configurations using executable features can be activated: " + string.Join(", ", unsupported.DefaultIfEmpty("unavailable-or-excluded-references")) + ".");
            }
            if (model.State == "configured")
            {
                var current = await DiscountViewAsync(row, ct);
                if (!current.Readiness.ConfigurationReady) throw PosException.Conflict("Configuration has unavailable or excluded references; correct it before marking configured.");
            }
            row.State = model.State; row.Revision = NextDiscountRevision(row.Revision); row.ModifiedOn = DateTime.UtcNow;
            AddDiscountVersion(row);
            AuditOrganization(organizationId, "Alpha.Discount.LifecycleChanged", id, reason: model.State);
            return await DiscountViewAsync(row, ct);
        }, ct);
    }
    public async Task<ResponseMessage> DiscountHistoryAsync(Guid organizationId, Guid id, Pagination page, CancellationToken ct)
    {
        await DiscountOrganizationAsync(organizationId, ct);
        await FindDiscountAsync(organizationId, id, ct);
        if (!string.IsNullOrEmpty(page.SearchString)) throw DiscountValidation.Error("searchString", "Version history does not support search.");
        var versions = await Repository.DiscountVersionsAsync(organizationId, id, page, ct);
        return ResponseMessage.Ok(new DataListResponse<VersionView>(versions.Items.Select(x => new VersionView(x.Revision, x.State, ReadDiscountConfiguration(x.ConfigurationJson), x.ActorId, x.CreatedOn)).ToArray(), versions.TotalCount, versions.CurrentPage, versions.PageSize));
    }
    public async Task<ResponseMessage> DiscountPolicyAsync(Guid organizationId, CancellationToken ct)
    {
        await DiscountOrganizationAsync(organizationId, ct);
        var policy = await FindDiscountPolicyAsync(organizationId, ct);
        return ResponseMessage.Ok(new PolicyView(organizationId, policy?.Revision ?? 0, ReadPolicyProducts(policy)));
    }
    public async Task<ResponseMessage> SaveDiscountPolicyAsync(Guid organizationId, PolicyInput model, string key, CancellationToken ct)
    {
        await DiscountOrganizationAsync(organizationId, ct);
        return await MutateAsync("Alpha.Discount.Policy", key, new { organizationId, model }, async () =>
        {
            await DiscountOrganizationAsync(organizationId, ct);
            var ids = DiscountValidation.PolicyIds(model.ProductIds);
            var policy = await FindDiscountPolicyAsync(organizationId, ct);
            if (model.ExpectedRevision < 0 || model.ExpectedRevision != (policy?.Revision ?? 0)) throw PosException.Conflict("Exclusion policy revision changed. Reload before saving.");
            var catalog = await Repository.DiscountReferenceCatalogAsync(organizationId, [], [], ids, ct);
            if (ids.Except(catalog.Products.Select(x => x.Id)).Any()) throw DiscountValidation.Error("productIds", "Every excluded product must exist in the target organization.");
            if (policy == null) { policy = new DiscountExclusionPolicy { OrganizationId = organizationId }; Repository.Add(policy); }
            else policy.Revision = NextDiscountRevision(policy.Revision);
            policy.ProductIdsJson = JsonSerializer.Serialize(ids, JsonOptions);
            await ReplaceDiscountReferencesAsync(organizationId, null, policy.Id, ids.Select(id => new DiscountReference { OrganizationId = organizationId, ProductId = id, Kind = "global-product" }).ToList(), ct);
            Repository.Add(new DiscountExclusionPolicyVersion { OrganizationId = organizationId, PolicyId = policy.Id, Revision = policy.Revision, ProductIdsJson = policy.ProductIdsJson, ActorId = ActorId });
            AuditOrganization(organizationId, "Alpha.Discount.GlobalExclusionsChanged", policy.Id);
            return new PolicyView(organizationId, policy.Revision, ids);
        }, ct);
    }
    public async Task<ResponseMessage> DiscountPolicyHistoryAsync(Guid organizationId, Pagination page, CancellationToken ct)
    {
        await DiscountOrganizationAsync(organizationId, ct);
        if (!string.IsNullOrEmpty(page.SearchString)) throw DiscountValidation.Error("searchString", "Version history does not support search.");
        var policy = await FindDiscountPolicyAsync(organizationId, ct);
        if (policy == null) return ResponseMessage.Ok(new DataListResponse<PolicyVersionView>([], 0, page.CurrentPage, page.PageSize));
        var history = await Repository.DiscountPolicyVersionsAsync(organizationId, policy.Id, page, ct);
        return ResponseMessage.Ok(new DataListResponse<PolicyVersionView>(history.Items.Select(x => new PolicyVersionView(x.Revision, JsonSerializer.Deserialize<Guid[]>(x.ProductIdsJson, JsonOptions)!, x.ActorId, x.CreatedOn)).ToArray(), history.TotalCount, history.CurrentPage, history.PageSize));
    }
    private void AddDiscountVersion(DiscountConfiguration row) => Repository.Add(new DiscountConfigurationVersion { OrganizationId = row.OrganizationId, DiscountId = row.Id, Revision = row.Revision, State = row.State, ConfigurationJson = row.ConfigurationJson, ActorId = ActorId });
    private Task<ReferenceCatalog> DiscountCatalogAsync(Guid organizationId, List<DiscountReference> references, CancellationToken ct) => Repository.DiscountReferenceCatalogAsync(organizationId,
        references.Where(x => x.StoreId.HasValue).Select(x => x.StoreId!.Value).Distinct().ToArray(),
        references.Where(x => x.CategoryId.HasValue).Select(x => x.CategoryId!.Value).Distinct().ToArray(),
        references.Where(x => x.ProductId.HasValue).Select(x => x.ProductId!.Value).Distinct().ToArray(), ct);
    private async Task ReplaceDiscountReferencesAsync(Guid organizationId, Guid? discountId, Guid? policyId, List<DiscountReference> desired, CancellationToken ct)
    {
        var current = await Repository.DiscountReferencesAsync(organizationId, discountId, policyId, ct);
        static (string, Guid?, Guid?, Guid?) Identity(DiscountReference value) => (value.Kind, value.ProductId, value.CategoryId, value.StoreId);
        var desiredIds = desired.Select(Identity).ToHashSet();
        var currentIds = current.Select(Identity).ToHashSet();
        foreach (var reference in current.Where(x => !desiredIds.Contains(Identity(x)))) Repository.Remove(reference);
        foreach (var reference in desired.Where(x => !currentIds.Contains(Identity(x))))
        { reference.DiscountId = discountId; reference.PolicyId = policyId; Repository.Add(reference); }
    }
    private async Task<DiscountView> DiscountViewAsync(DiscountConfiguration row, CancellationToken ct)
    {
        var value = ReadDiscountConfiguration(row.ConfigurationJson);
        var policy = await FindDiscountPolicyAsync(row.OrganizationId, ct);
        var catalog = await DiscountCatalogAsync(row.OrganizationId, DiscountTargeting.References(row.OrganizationId, value), ct);
        var errors = DiscountTargeting.ReferenceErrors(value, catalog, ReadPolicyProducts(policy).ToHashSet());
        return BuildDiscountView(row, value, policy, errors);
    }
    private static DiscountView BuildDiscountView(DiscountConfiguration row, ConfigurationInput value, DiscountExclusionPolicy? policy, Dictionary<string, string[]> errors)
    {
        var blockers = DiscountEngine.UnsupportedFeatures(value);
        if (errors.Count != 0) blockers.Add("unavailable-or-excluded-references");
        if (row.State != DiscountEngine.ActiveState) blockers.Add("not-active");
        return new(row.Id, row.OrganizationId, row.State, row.Revision, value, new(errors.Count == 0, blockers.Count == 0, blockers.ToArray()), policy?.Revision ?? 0, row.CreatedOn, row.ModifiedOn);
    }
}

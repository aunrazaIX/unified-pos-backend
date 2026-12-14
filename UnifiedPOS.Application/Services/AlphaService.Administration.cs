using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.AuthDTO;
using static UnifiedPOS.Application.DTOs.OrganizationDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public async Task<ResponseMessage> InspectLegacyAsync(Guid organizationId, string kind, Guid? id, Pagination page, CancellationToken ct)
    {
        if (!Platform) throw PosException.Forbidden();
        await OrganizationScopeAsync(organizationId, ct);
        var records = await Repository.InspectLegacyAsync(organizationId, kind, id, page, ct);
        if (id.HasValue && records.TotalCount == 0) throw PosException.Missing();
        return ResponseMessage.Ok(records);
    }

    private async Task<StoreView> MapStoreAsync(Location x, CancellationToken ct) => new(x.Id, x.OrganizationId, x.Name, x.Address, x.City, x.Region, x.PostalCode, x.Country, x.TimeZoneId, x.Hours, x.TaxSettingsNotes, x.ReceiptSettingsNotes, x.IsActive, x.TaxEnabled, x.TaxRateBasisPoints, x.TaxMode, x.TaxConfigurationRevision, x.GoogleMapsUrl, (await Repository.StoreImagesAsync(x.Id, ct)).Select(MapImage).ToArray(), x.Latitude, x.Longitude);

    public async Task<ResponseMessage> InspectRecordAsync(string kind, Guid id, CancellationToken ct)
    {
        switch (kind)
        {
            case "organization":
                await OrganizationScopeAsync(id, ct);
                var organization = await Repository.FindAsync<Organization>(x => x.Id == id, ct) ?? throw PosException.Missing();
                return ResponseMessage.Ok(new OrganizationView(organization.Id, organization.Name, organization.Currency));
            case "store":
                var store = await Repository.FindAsync<Location>(x => x.Id == id, ct) ?? throw PosException.Missing();
                await StoreScopeAsync(store.OrganizationId, id, false, ct);
                return ResponseMessage.Ok(await MapStoreAsync(store, ct));
            case "register":
                var register = await Repository.FindAsync<Register>(x => x.Id == id, ct) ?? throw PosException.Missing();
                var location = await Repository.FindAsync<Location>(x => x.Id == register.LocationId, ct) ?? throw PosException.Missing();
                await StoreScopeAsync(location.OrganizationId, location.Id, false, ct);
                if (request.Role == UserRole.Cashier) await CashierRegisterAsync(id, ct);
                return ResponseMessage.Ok(MapRegister(register));
            case "user":
                var user = await uow.UserRepository.FindUserAsync(x => x.Id == id, ct, false) ?? throw PosException.Missing();
                await OrganizationScopeAsync(user.OrganizationId, ct);
                if (request.Role == UserRole.Cashier && id != ActorId) throw PosException.Forbidden();
                if (request.Role == UserRole.Manager)
                {
                    var selected = await SelectedStoreAsync(ct);
                    if (id != ActorId && (user.Role != UserRole.Cashier || !user.Locations.Any(x => x.LocationId == selected))) throw PosException.Forbidden();
                }
                return ResponseMessage.Ok(new AccountView(user.Id, user.DisplayName == "" ? user.UserName : user.DisplayName, user.UserName, user.Role, user.IsActive, user.Locations.Select(x => x.LocationId).ToArray(), user.Registers.Select(x => x.RegisterId).ToArray()));
            default: throw PosException.Invalid("Unknown record kind.");
        }
    }

    public async Task<ResponseMessage> OrganizationsAsync(Pagination page, CancellationToken ct)
    {
        await ActorAsync(ct);
        if (!Platform && !OrganizationAdmin) throw PosException.Forbidden();
        return ResponseMessage.Ok(await Repository.PageAsync<Organization, OrganizationView>(x => (Platform ? x.Id != OrgId : x.Id == OrgId) && (page.SearchString == null || x.Name.Contains(page.SearchString)), x => new OrganizationView(x.Id, x.Name, x.Currency), page, ct));
    }

    public Task<ResponseMessage> SaveOrganizationAsync(Guid? id, OrganizationInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Organization.Save", key, new { id, model }, async () =>
    {
        await ActorAsync(ct);
        if (!Platform && (!OrganizationAdmin || !id.HasValue || id.Value != OrgId)) throw PosException.Forbidden();
        var organization = id.HasValue ? await Repository.FindAsync<Organization>(x => x.Id == id, ct) ?? throw PosException.Missing() : new Organization();
        if (string.IsNullOrWhiteSpace(model.Name)) throw PosException.Invalid("Organization name is required.");
        if (id.HasValue && organization.Currency != model.Currency) throw PosException.Conflict("Currency changes require an explicit pricing migration contract.");
        var name = model.Name.Trim();
        var normalizedName = name.ToUpperInvariant();
        if (await Repository.AnyAsync<Organization>(x => x.Id != id && x.Name.ToUpper() == normalizedName, ct)) throw PosException.Conflict("An organization with this name already exists.");
        organization.Name = name; organization.Currency = model.Currency;
        if (!id.HasValue) Repository.Add(organization);
        AuditOrganization(organization.Id, "Alpha.Organization.Saved", organization.Id);
        return new OrganizationView(organization.Id, organization.Name, organization.Currency);
    }, ct);

    public async Task<ResponseMessage> StoresAsync(Guid organizationId, Pagination page, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        var actor = await ActorAsync(ct);
        var ids = actor.Locations.Select(x => x.LocationId).ToArray();
        return ResponseMessage.Ok(await Repository.PageAsync<Location, StoreView>(x => x.OrganizationId == organizationId && (Platform || OrganizationAdmin || ids.Contains(x.Id)) && (page.SearchString == null || x.Name.Contains(page.SearchString)),
            x => new StoreView(x.Id, x.OrganizationId, x.Name, x.Address, x.City, x.Region, x.PostalCode, x.Country, x.TimeZoneId, x.Hours, x.TaxSettingsNotes, x.ReceiptSettingsNotes, x.IsActive, x.TaxEnabled, x.TaxRateBasisPoints, x.TaxMode, x.TaxConfigurationRevision, x.GoogleMapsUrl, x.LocationImages.OrderBy(i => i.DisplayOrder).Select(i => new StoreImageView(i.Id, i.DisplayOrder, i.FileName, i.ContentType, i.SizeBytes, i.Width, i.Height, i.CreatedOn, "/api/v1/alpha/stores/" + x.Id + "/location-images/" + i.Id)).ToArray(), x.Latitude, x.Longitude), page, ct));
    }

    public Task<ResponseMessage> SaveStoreAsync(Guid organizationId, Guid? id, LocationRequest model, string key, CancellationToken ct) => MutateAsync("Alpha.Store.Save", key, new { organizationId, id, model }, async () =>
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (!Platform && (!OrganizationAdmin || organizationId != OrgId)) throw PosException.Forbidden();
        if (string.IsNullOrWhiteSpace(model.Name) || string.IsNullOrWhiteSpace(model.Address)) throw PosException.Invalid("Store name and address are required.");
        try { TimeZoneInfo.FindSystemTimeZoneById(model.TimeZoneId); }
        catch (TimeZoneNotFoundException) { throw PosException.Invalid("Unknown time zone."); }
        catch (InvalidTimeZoneException) { throw PosException.Invalid("Invalid time zone."); }
        var mapsUrl = StoreMediaPolicy.ValidateMapsUrl(model.GoogleMapsUrl);
        var store = id.HasValue ? await Repository.FindAsync<Location>(x => x.Id == id && x.OrganizationId == organizationId, ct) ?? throw PosException.Missing() : new Location { OrganizationId = organizationId };
        if (model.TaxRate != 0 || !string.IsNullOrWhiteSpace(model.ReceiptHeader)) throw PosException.Conflict("Tax and receipt configuration use the existing explicit contracts.");
        var taxFields = new[] { model.TaxEnabled.HasValue, model.TaxRateBasisPoints.HasValue, model.TaxMode.HasValue };
        if (taxFields.Any(x => x) && !taxFields.All(x => x)) throw PosException.Invalid("Supply taxEnabled, taxRateBasisPoints and taxMode together.");
        if (taxFields.All(x => x))
        {
            AlphaTaxCalculator.ValidateSettings(model.TaxRateBasisPoints!.Value, model.TaxMode!.Value);
            if (store.TaxEnabled != model.TaxEnabled || store.TaxRateBasisPoints != model.TaxRateBasisPoints || store.TaxMode != model.TaxMode)
                store.TaxConfigurationRevision = checked(store.TaxConfigurationRevision + 1);
            store.TaxEnabled = model.TaxEnabled!.Value;
            store.TaxRateBasisPoints = model.TaxRateBasisPoints.Value;
            store.TaxMode = model.TaxMode.Value;
        }
        if (id.HasValue && !model.IsActive)
        {
            var registers = await uow.OrganizationRepository.ListRegistersAsync(x => x.LocationId == store.Id, ct);
            var registerIds = registers.Select(x => x.Id).ToArray();
            if (await uow.RegisterRepository.AnyShiftsAsync(x => registerIds.Contains(x.RegisterId) && x.ClosedOn == null, ct)) throw PosException.Conflict("Close active shifts before disabling a store.");
        }
        if (model.GoogleMapsUrl != null) store.GoogleMapsUrl = mapsUrl;
        store.City = model.City.Trim(); store.Region = model.Region.Trim(); store.PostalCode = model.PostalCode.Trim(); store.Country = model.Country.Trim(); store.TaxSettingsNotes = model.TaxSettingsNotes.Trim(); store.ReceiptSettingsNotes = model.ReceiptSettingsNotes.Trim();
        store.Name = model.Name.Trim(); store.Address = model.Address.Trim(); store.TimeZoneId = model.TimeZoneId; store.Hours = model.Hours; store.IsActive = model.IsActive;
        if (!id.HasValue) Repository.Add(store);
        AuditOrganization(organizationId, "Alpha.Store.Saved", store.Id, store.Id);
        return await MapStoreAsync(store, ct);
    }, ct);

    public async Task<ResponseMessage> RegistersAsync(Guid organizationId, Guid storeId, Pagination page, CancellationToken ct)
    {
        await StoreScopeAsync(organizationId, storeId, false, ct);
        var actor = await ActorAsync(ct);
        var assigned = actor.Registers.Select(x => x.RegisterId).ToArray();
        var onlineSince = DateTime.UtcNow - RegisterOnlineWindow;
        return ResponseMessage.Ok(await Repository.PageAsync<Register, RegisterView>(x => x.LocationId == storeId && (request.Role != UserRole.Cashier || assigned.Contains(x.Id)) && (page.SearchString == null || x.Name.Contains(page.SearchString)),
            x => new RegisterView(x.Id, x.LocationId, x.Name, x.IsActive, x.LastSeenAt, x.LastSeenAt >= onlineSince, x.ReceiptPrinter, x.Scanner, x.CardTerminalLabel), page, ct));
    }

    public Task<ResponseMessage> SaveRegisterAsync(Guid storeId, Guid? id, RegisterRequest model, string key, CancellationToken ct) => MutateAsync("Alpha.Register.Save", key, new { storeId, id, model }, async () =>
    {
        var store = await AdministrativeStoreAsync(storeId, ct);
        if (string.IsNullOrWhiteSpace(model.Name)) throw PosException.Invalid("Register name is required.");
        var register = id.HasValue ? await Repository.FindAsync<Register>(x => x.Id == id && x.LocationId == storeId, ct) ?? throw PosException.Missing() : new Register { LocationId = storeId };
        if (!model.IsActive && await uow.RegisterRepository.AnyShiftsAsync(x => x.RegisterId == register.Id && x.ClosedOn == null, ct)) throw PosException.Conflict("Close the active shift before disabling a register.");
        register.Name = model.Name.Trim(); register.IsActive = model.IsActive;
        if (!id.HasValue) Repository.Add(register);
        AuditOrganization(store.OrganizationId, "Alpha.Register.Saved", register.Id, storeId);
        return MapRegister(register);
    }, ct);

    public async Task<ResponseMessage> AccountsAsync(Guid organizationId, Guid? storeId, Pagination page, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        if (request.Role == UserRole.Manager)
        {
            var selected = await SelectedStoreAsync(ct);
            if (storeId.HasValue && storeId != selected) throw PosException.Forbidden();
            storeId = selected;
        }
        if (storeId.HasValue) await StoreScopeAsync(organizationId, storeId.Value, false, ct);
        return ResponseMessage.Ok(await Repository.PageAsync<User, AccountView>(x => x.OrganizationId == organizationId && x.Role != UserRole.PlatformAdmin && (!storeId.HasValue || x.Locations.Any(l => l.LocationId == storeId)) &&
            (request.Role != UserRole.Manager || x.Role == UserRole.Cashier) && (page.SearchString == null || x.UserName.Contains(page.SearchString)),
            x => new AccountView(x.Id, x.DisplayName == "" ? x.UserName : x.DisplayName, x.UserName, x.Role, x.IsActive, x.Locations.Select(l => l.LocationId).ToArray(), x.Registers.Select(r => r.RegisterId).ToArray()), page, ct));
    }

    public Task<ResponseMessage> AssignRegisterCashiersAsync(Guid storeId, Guid registerId, RegisterCashiersInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Register.Cashiers", key, new { storeId, registerId, model }, async () =>
    {
        var store = await AdministrativeStoreAsync(storeId, ct);
        if (!await Repository.AnyAsync<Register>(x => x.Id == registerId && x.LocationId == storeId && x.IsActive, ct)) throw PosException.Missing();
        if (model.CashierIds.Distinct().Count() != model.CashierIds.Length) throw PosException.Invalid("Duplicate cashier assignments are invalid.");
        var users = await Repository.RegisterCashiersAsync(storeId, registerId, model.CashierIds, ct);
        if (users.Count > 1000) throw PosException.Conflict("Assignment exceeds the interactive batch limit.");
        if (model.CashierIds.Any(id => !users.Any(x => x.Id == id && x.OrganizationId == store.OrganizationId && x.Role == UserRole.Cashier && x.IsActive && x.Locations.Count == 1 && x.Locations.Single().LocationId == storeId))) throw PosException.Invalid("Select active cashiers in this store.");
        if (users.Any(x => x.OrganizationId != store.OrganizationId || x.Role != UserRole.Cashier || x.Locations.Count != 1 || x.Locations.Single().LocationId != storeId))
            throw PosException.Invalid("Register memberships must reference cashiers in the target organization and store.");
        var changedIds = new List<Guid>();
        foreach (var user in users)
        {
            var assignment = user.Registers.SingleOrDefault(x => x.RegisterId == registerId);
            var selected = model.CashierIds.Contains(user.Id);
            if (selected && assignment == null) { user.Registers.Add(new UserRegister { UserId = user.Id, RegisterId = registerId }); changedIds.Add(user.Id); }
            if (!selected && assignment != null) { user.Registers.Remove(assignment); changedIds.Add(user.Id); }
        }
        var sessions = await Repository.ActiveSessionsAsync(changedIds.ToArray(), ct);
        if (sessions.Count > 10000) throw PosException.Conflict("Session revocation exceeds the interactive batch limit.");
        foreach (var session in sessions) session.Revoked = true;
        AuditOrganization(store.OrganizationId, "Alpha.Register.CashiersChanged", registerId, storeId);
        return new { RegisterId = registerId, model.CashierIds };
    }, ct);

    private async Task ValidateAssignmentsAsync(Guid organizationId, UserRole role, Guid[] stores, Guid[] registers, CancellationToken ct)
    {
        if (stores.Distinct().Count() != stores.Length || registers.Distinct().Count() != registers.Length) throw PosException.Invalid("Duplicate assignments are invalid.");
        if (role == UserRole.Cashier && stores.Length != 1) throw PosException.Invalid("A cashier must have exactly one store.");
        if (role is UserRole.Owner or UserRole.Admin && stores.Length != 0) throw PosException.Invalid("Organization admins do not receive store assignments.");
        if (role != UserRole.Cashier && registers.Length != 0) throw PosException.Invalid("Only cashiers receive register assignments.");
        var locations = await uow.OrganizationRepository.ListLocationsAsync(x => x.OrganizationId == organizationId && x.IsActive && stores.Contains(x.Id), ct);
        if (locations.Count != stores.Length) throw PosException.Invalid("Assignments must reference active stores in this organization.");
        var found = await uow.OrganizationRepository.ListRegistersAsync(x => registers.Contains(x.Id) && stores.Contains(x.LocationId) && x.IsActive, ct);
        if (found.Count != registers.Length) throw PosException.Invalid("Registers must be active and in the cashier's store.");
        if (request.Role == UserRole.Manager && (stores.Length != 1 || stores[0] != await SelectedStoreAsync(ct))) throw PosException.Forbidden();
    }

    private void AccountMutationRole(UserRole target)
    {
        if (Platform) { if (target is not (UserRole.Owner or UserRole.Admin or UserRole.Manager or UserRole.Cashier)) throw PosException.Forbidden(); }
        else if (OrganizationAdmin) { if (target is not (UserRole.Manager or UserRole.Cashier)) throw PosException.Forbidden(); }
        else if (request.Role == UserRole.Manager) { if (target != UserRole.Cashier) throw PosException.Forbidden(); }
        else throw PosException.Forbidden();
    }

    public Task<ResponseMessage> CreateAccountAsync(Guid organizationId, AccountInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Account.Create", key, new { organizationId, model.Name, model.UserName, model.Role, model.StoreIds, model.RegisterIds, Credential = OperationHash.Credential(model.Password, key, ActorId) }, async () =>
    {
        await OrganizationScopeAsync(organizationId, ct);
        AccountMutationRole(model.Role);
        if (model.Role == UserRole.Cashier && model.StoreIds.Length != 1) throw PosException.Invalid("New cashiers require exactly one store.");
        await ValidateAssignmentsAsync(organizationId, model.Role, model.StoreIds, model.RegisterIds, ct);
        if (string.IsNullOrWhiteSpace(model.UserName)) throw PosException.Invalid("User name is required.");
        var normalized = model.UserName.Trim().ToUpperInvariant();
        if (await Repository.AnyAsync<User>(x => x.NormalizedUserName == normalized, ct)) throw PosException.Conflict("User name already exists.");
        var user = new User { OrganizationId = organizationId, DisplayName = model.Name.Trim(), UserName = model.UserName.Trim(), NormalizedUserName = normalized, Role = model.Role };
        user.PasswordHash = hasher.HashPassword(user, model.Password);
        user.Locations = model.StoreIds.Select(id => new UserLocation { UserId = user.Id, LocationId = id }).ToList();
        user.Registers = model.RegisterIds.Select(id => new UserRegister { UserId = user.Id, RegisterId = id }).ToList();
        Repository.Add(user);
        AuditOrganization(organizationId, "Alpha.Account.Created", user.Id, model.Role == UserRole.Cashier ? model.StoreIds.Single() : null);
        return new AccountView(user.Id, user.DisplayName == "" ? user.UserName : user.DisplayName, user.UserName, user.Role, user.IsActive, model.StoreIds, model.RegisterIds);
    }, ct);

    public Task<ResponseMessage> AssignAccountAsync(Guid id, AssignmentInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Account.Assign", key, new { id, model }, async () =>
    {
        var user = await uow.UserRepository.FindUserAsync(x => x.Id == id, ct) ?? throw PosException.Missing();
        await OrganizationScopeAsync(user.OrganizationId, ct);
        AccountMutationRole(user.Role);
        if (request.Role == UserRole.Manager && (user.Locations.Count != 1 || user.Locations.Single().LocationId != await SelectedStoreAsync(ct))) throw PosException.Forbidden();
        await ValidateAssignmentsAsync(user.OrganizationId, user.Role, model.StoreIds, model.RegisterIds, ct);
        foreach (var old in user.Locations.Where(x => !model.StoreIds.Contains(x.LocationId)).ToArray()) user.Locations.Remove(old);
        foreach (var storeId in model.StoreIds.Where(id => !user.Locations.Any(x => x.LocationId == id))) user.Locations.Add(new UserLocation { UserId = id, LocationId = storeId });
        foreach (var old in user.Registers.Where(x => !model.RegisterIds.Contains(x.RegisterId)).ToArray()) user.Registers.Remove(old);
        foreach (var registerId in model.RegisterIds.Where(id => !user.Registers.Any(x => x.RegisterId == id))) user.Registers.Add(new UserRegister { UserId = id, RegisterId = registerId });
        // Live middleware validates assignments; revoke all sessions as defense in depth.
        await RevokeSessionsAsync(id, ct);
        AuditOrganization(user.OrganizationId, "Alpha.Account.AssignmentsChanged", id, user.Role == UserRole.Cashier ? model.StoreIds.Single() : null);
        return new AccountView(user.Id, user.DisplayName == "" ? user.UserName : user.DisplayName, user.UserName, user.Role, user.IsActive, model.StoreIds, model.RegisterIds);
    }, ct);

    private async Task RevokeSessionsAsync(Guid id, CancellationToken ct)
    {
        // Page explicitly so accounts with many expired sessions cannot evade revocation.
        while (true)
        {
            var sessions = await uow.UserRepository.ListSessionsAsync(x => x.UserId == id && !x.Revoked, ct, true, 1000);
            var pending = sessions.Where(x => !x.Revoked).ToArray();
            foreach (var session in pending) session.Revoked = true;
            if (sessions.Count < 1000 || pending.Length == 0) break;
            // Persist inside the surrounding transaction before fetching the next batch.
            await uow.SaveChangesAsync(ct);
        }
    }

    public Task<ResponseMessage> DeleteRecordAsync(string kind, Guid id, string key, CancellationToken ct) => MutateAsync("Alpha.Record.Delete", key, new { kind, id }, async () =>
    {
        Entity entity;
        switch (kind)
        {
            case "organization":
                await ActorAsync(ct);
                if (!Platform) throw PosException.Forbidden();
                entity = await Repository.FindAsync<Organization>(x => x.Id == id, ct) ?? throw PosException.Missing();
                if (await Repository.AnyAsync<User>(x => x.OrganizationId == id && x.Role == UserRole.PlatformAdmin, ct))
                    throw PosException.Conflict("Organizations containing platform administrators cannot be deleted.");
                await Repository.DeleteOrganizationDependentsAsync(id, ct);
                Repository.Remove(entity);
                AuditOrganization(OrgId, "Alpha.Organization.Deleted", id);
                return null;
            case "store":
                var store = await Repository.FindAsync<Location>(x => x.Id == id, ct) ?? throw PosException.Missing();
                await StoreMediaAdminAsync(store.OrganizationId, id, ct);
                entity = store;
                break;
            case "register":
                var register = await Repository.FindAsync<Register>(x => x.Id == id, ct) ?? throw PosException.Missing();
                await AdministrativeStoreAsync(register.LocationId, ct); entity = register;
                break;
            case "user":
                var user = await uow.UserRepository.FindUserAsync(x => x.Id == id, ct) ?? throw PosException.Missing();
                if (id == ActorId) throw PosException.Forbidden();
                await OrganizationScopeAsync(user.OrganizationId, ct); AccountMutationRole(user.Role);
                if (request.Role == UserRole.Manager && (user.Locations.Count != 1 || user.Locations.Single().LocationId != await SelectedStoreAsync(ct))) throw PosException.Forbidden();
                entity = user;
                break;
            default: throw PosException.Invalid("Unknown record kind.");
        }
        if (await Repository.HasDependenciesAsync(kind, id, ct)) throw PosException.Conflict("Remove assignments and dependent records before deletion; historical records cannot be removed.");
        var accountStoreId = entity is User targetAccount && targetAccount.Locations.Count == 1 ? targetAccount.Locations.Single().LocationId : (Guid?)null;
        if (entity is User account)
        {
            var sessions = await uow.UserRepository.ListSessionsAsync(x => x.UserId == id, ct, true, 10001);
            if (sessions.Count > 10000) throw PosException.Conflict("Account session cleanup exceeds the interactive batch limit.");
            foreach (var session in sessions) Repository.Remove(session);
            account.Registers.Clear(); account.Locations.Clear();
        }
        var auditStoreId = entity switch { Location store => (Guid?)store.Id, Register register => register.LocationId, User => accountStoreId, _ => null };
        var auditOrganizationId = entity switch
        {
            Organization organization => organization.Id,
            User user => user.OrganizationId,
            Location store => store.OrganizationId,
            Register register => (await Repository.FindAsync<Location>(x => x.Id == register.LocationId, ct) ?? throw PosException.Missing()).OrganizationId,
            _ => throw new InvalidOperationException("Unknown administrative entity.")
        };
        Repository.Remove(entity); AuditOrganization(auditOrganizationId, "Alpha.Record.Deleted", id, auditStoreId);
        return null;
    }, ct);
}

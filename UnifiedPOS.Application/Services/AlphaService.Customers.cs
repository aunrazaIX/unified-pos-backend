using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    private static readonly Regex PhonePattern = new(@"^\+?[0-9][0-9 ()-]{4,19}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly EmailAddressAttribute EmailValidator = new();

    public async Task<ResponseMessage> CustomersAsync(Guid organizationId, Pagination page, CancellationToken ct)
    {
        await CustomerReadScopeAsync(organizationId, ct);
        var search = string.IsNullOrWhiteSpace(page.SearchString) ? null : page.SearchString.Trim();
        return ResponseMessage.Ok(await Repository.PageAsync<Customer, CustomerView>(x => x.OrganizationId == organizationId && x.DeletedOn == null &&
            (search == null || x.Name.Contains(search) || (x.Phone != null && x.Phone.Contains(search))), x => MapCustomer(x), page, ct));
    }

    public async Task<ResponseMessage> CustomerAsync(Guid id, CancellationToken ct)
    {
        var customer = await Repository.FindAsync<Customer>(x => x.Id == id && x.DeletedOn == null, ct) ?? throw PosException.Missing();
        // A customer outside the actor's organization is reported as missing, never as forbidden, to avoid confirming it exists.
        if (!Platform && customer.OrganizationId != OrgId) throw PosException.Missing();
        await CustomerReadScopeAsync(customer.OrganizationId, ct);
        return ResponseMessage.Ok(MapCustomer(customer));
    }

    public Task<ResponseMessage> CreateCustomerAsync(Guid organizationId, CustomerInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Customer.Create", key, new { organizationId, model }, async () =>
    {
        // PlatformAdmin targets the route organization explicitly; the scope check returns 404 when it does not exist.
        await CustomerReadScopeAsync(organizationId, ct);
        var customer = new Customer { OrganizationId = organizationId };
        await ApplyCustomerAsync(customer, model, ct);
        Repository.Add(customer);
        AuditOrganization(organizationId, "Alpha.Customer.Created", customer.Id);
        return MapCustomer(customer);
    }, ct);

    public Task<ResponseMessage> UpdateCustomerAsync(Guid id, CustomerUpdateInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Customer.Update", key, new { id, model }, async () =>
    {
        var customer = await ManagedCustomerAsync(id, model.ExpectedRevision, ct);
        await ApplyCustomerAsync(customer, model, ct);
        customer.Revision++;
        customer.ModifiedOn = DateTime.UtcNow;
        AuditOrganization(customer.OrganizationId, "Alpha.Customer.Updated", id);
        return MapCustomer(customer);
    }, ct);

    public Task<ResponseMessage> DeleteCustomerAsync(Guid id, RevisionInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Customer.Delete", key, new { id, model }, async () =>
    {
        // Deletion stays with tenant administrators; platform access covers listing, creation and updates only.
        if (Platform) throw PosException.Forbidden();
        var customer = await ManagedCustomerAsync(id, model.ExpectedRevision, ct);
        customer.DeletedOn = DateTime.UtcNow;
        customer.Revision++;
        AuditOrganization(customer.OrganizationId, "Alpha.Customer.Deleted", id);
        return null;
    }, ct);

    // Attaches an optional customer to a draft line-up; validated on every quote and save.
    private async Task<Customer?> DraftCustomerAsync(Guid? customerId, CancellationToken ct) => customerId is not Guid id ? null
        : await Repository.FindAsync<Customer>(x => x.Id == id && x.OrganizationId == OrgId && x.DeletedOn == null, ct) ?? throw PosException.Invalid("Customer is not available in this organization.");

    private async Task CustomerReadScopeAsync(Guid organizationId, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        if (request.Role == UserRole.Manager) await StoreScopeAsync(organizationId, await SelectedStoreAsync(ct), false, ct);
        if (request.Role == UserRole.Cashier)
        {
            var actor = await ActorAsync(ct);
            if (actor.Locations.Count != 1 || actor.Registers.Count == 0) throw PosException.Forbidden();
            await StoreScopeAsync(organizationId, actor.Locations.Single().LocationId, false, ct);
        }
    }

    private async Task<Customer> ManagedCustomerAsync(Guid id, long expectedRevision, CancellationToken ct)
    {
        if (request.Role is not (UserRole.PlatformAdmin or UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
        var platform = Platform;
        var organizationId = OrgId;
        var customer = await Repository.FindAsync<Customer>(x => x.Id == id && (platform || x.OrganizationId == organizationId) && x.DeletedOn == null, ct) ?? throw PosException.Missing();
        await CustomerReadScopeAsync(customer.OrganizationId, ct);
        if (customer.Revision != expectedRevision) throw PosException.Conflict("Customer revision is stale. Reload before saving.");
        return customer;
    }

    private async Task ApplyCustomerAsync(Customer customer, CustomerInput model, CancellationToken ct)
    {
        var name = model.Name?.Trim() ?? "";
        var phone = string.IsNullOrWhiteSpace(model.Phone) ? null : model.Phone.Trim();
        var email = string.IsNullOrWhiteSpace(model.Email) ? null : model.Email.Trim().ToLowerInvariant();
        var notes = model.Notes?.Trim() ?? "";
        if (name.Length is < 1 or > 160) throw PosException.Invalid("Name must be 1–160 characters.");
        if (phone != null && !PhonePattern.IsMatch(phone)) throw PosException.Invalid("Phone must be 5–20 digits, spaces, dashes or parentheses, optionally starting with +.");
        if (email != null && (email.Length > 254 || !EmailValidator.IsValid(email))) throw PosException.Invalid("Email is not valid.");
        if (notes.Length > 1000) throw PosException.Invalid("Notes must be at most 1000 characters.");
        if (phone != null && await Repository.AnyAsync<Customer>(x => x.OrganizationId == customer.OrganizationId && x.Id != customer.Id && x.DeletedOn == null && x.Phone == phone, ct))
            throw PosException.Conflict("Another customer in this organization already uses this phone number.");
        customer.Name = name; customer.Phone = phone; customer.Email = email; customer.Notes = notes;
    }

    private static CustomerView MapCustomer(Customer x) => new(x.Id, x.OrganizationId, x.Name, x.Phone, x.Email, x.Notes, x.Revision, x.CreatedOn, x.ModifiedOn);
}

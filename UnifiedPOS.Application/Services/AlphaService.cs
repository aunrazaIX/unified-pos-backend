using System.Linq.Expressions;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService(IUnitOfWork uow, IRequestContext request, IPasswordHasher<User> hasher)
    : ServiceBase(uow, request), IAlphaService
{
    private IAlphaRepository Repository => uow.AlphaRepository;
    private void AuditOrganization(Guid organizationId, string action, Guid id, Guid? storeId = null, string? reason = null) => Repository.Add(new AuditEvent
        { OrganizationId = organizationId, ActorId = ActorId, Action = action, EntityId = id, LocationId = storeId, Reason = reason });
    private bool Platform => request.Role == UserRole.PlatformAdmin;
    private bool OrganizationAdmin => request.Role is UserRole.Owner or UserRole.Admin;

    private async Task<User> ActorAsync(CancellationToken ct) =>
        await uow.UserRepository.FindUserAsync(x => x.Id == ActorId && x.OrganizationId == OrgId && x.IsActive && x.Role == request.Role, ct, false)
        ?? throw PosException.Forbidden();

    private async Task OrganizationScopeAsync(Guid organizationId, CancellationToken ct)
    {
        await ActorAsync(ct);
        if (!Platform && organizationId != OrgId) throw PosException.Forbidden();
        if (!await Repository.AnyAsync<Organization>(x => x.Id == organizationId, ct)) throw PosException.Missing();
    }

    private async Task<Guid> SelectedStoreAsync(CancellationToken ct)
    {
        var actor = await ActorAsync(ct);
        var session = await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, ct, false)
            ?? throw new PosException(401, "Session expired or revoked.");
        if (!session.SelectedStoreId.HasValue || !actor.Locations.Any(x => x.LocationId == session.SelectedStoreId))
            throw PosException.Forbidden();
        return session.SelectedStoreId.Value;
    }

    private async Task<Location> StoreScopeAsync(Guid organizationId, Guid storeId, bool mutate, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId && x.OrganizationId == organizationId, ct) ?? throw PosException.Missing();
        if (Platform) return store;
        if (OrganizationAdmin) return store;
        if (request.Role == UserRole.Manager)
        {
            if (await SelectedStoreAsync(ct) != storeId) throw PosException.Forbidden();
        }
        else
        {
            var actor = await ActorAsync(ct);
            if (mutate || actor.Locations.Count != 1 || actor.Locations.Single().LocationId != storeId) throw PosException.Forbidden();
        }
        if (!store.IsActive) throw PosException.Forbidden();
        return store;
    }

    // Derive tenant authority from the persisted store, never the platform actor's home tenant.
    private async Task<Location> AdministrativeStoreAsync(Guid storeId, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        return await StoreScopeAsync(store.OrganizationId, storeId, true, ct);
    }

    private async Task<(Register Register, Location Store, User Actor)> CashierRegisterAsync(Guid id, CancellationToken ct)
    {
        var actor = await ActorAsync(ct);
        if (actor.Role != UserRole.Cashier || actor.Locations.Count != 1 || !actor.Registers.Any(x => x.RegisterId == id)) throw PosException.Forbidden();
        var register = await Repository.FindAsync<Register>(x => x.Id == id && x.IsActive, ct) ?? throw PosException.Forbidden();
        var store = await StoreScopeAsync(OrgId, register.LocationId, false, ct);
        return (register, store, actor);
    }

    public async Task<ResponseMessage> ContextAsync(CancellationToken ct)
    {
        var actor = await ActorAsync(ct);
        var session = await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, ct, false)
            ?? throw new PosException(401, "Session expired or revoked.");
        return ResponseMessage.Ok(new { actor.Id, Name = actor.DisplayName == "" ? actor.UserName : actor.DisplayName, actor.UserName, actor.OrganizationId, actor.Role, session.SelectedStoreId,
            StoreIds = actor.Locations.Select(x => x.LocationId), RegisterIds = actor.Registers.Select(x => x.RegisterId) });
    }

    public Task<ResponseMessage> SelectStoreAsync(SelectStoreInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Store.Select", key, model, async () =>
    {
        var actor = await ActorAsync(ct);
        if (actor.Role != UserRole.Manager || !actor.Locations.Any(x => x.LocationId == model.StoreId)) throw PosException.Forbidden();
        if (!await Repository.AnyAsync<Location>(x => x.Id == model.StoreId && x.OrganizationId == OrgId && x.IsActive, ct)) throw PosException.Forbidden();
        var session = await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, ct) ?? throw new PosException(401, "Session expired or revoked.");
        session.SelectedStoreId = model.StoreId;
        return new { SelectedStoreId = model.StoreId };
    }, ct);

    private async Task<Expression<Func<CheckoutDraft, bool>>> ActivityScopeAsync(Guid organizationId, Guid? storeId, CancellationToken ct)
    {
        await OrganizationScopeAsync(organizationId, ct);
        var store = storeId;
        if (request.Role == UserRole.Manager) store = await SelectedStoreAsync(ct);
        var actor = await ActorAsync(ct);
        if (request.Role == UserRole.Cashier)
        {
            if (actor.Locations.Count != 1) throw PosException.Forbidden();
            store = actor.Locations.Single().LocationId;
        }
        if (storeId.HasValue && store.HasValue && storeId != store) throw PosException.Forbidden();
        if (store.HasValue) await StoreScopeAsync(organizationId, store.Value, false, ct);
        var cashier = request.Role == UserRole.Cashier;
        var registerIds = actor.Registers.Select(x => x.RegisterId).ToArray();
        return x => x.DeletedOn == null && x.OrganizationId == organizationId && (!store.HasValue || x.StoreId == store) && (!cashier || (x.CashierId == ActorId && registerIds.Contains(x.RegisterId)));
    }
}

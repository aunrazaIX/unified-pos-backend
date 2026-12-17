using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>
/// What the staff-facing loyalty services share: who may work at which store, answered with the POS rules (owners and
/// admins any store of the organization, managers their selected store, cashiers their assigned store) and reported
/// as loyalty errors.
/// </summary>
public abstract class LoyaltyServiceBase(IUnitOfWork uow, IRequestContext request) : ServiceBase(uow, request)
{
    private const int HttpForbidden = 403;
    private const int HttpNotFound = 404;

    /// <summary>Platform admins work on the organization named by the request, across all its stores.</summary>
    protected bool IsPlatform => request.Role == UserRole.PlatformAdmin;

    /// <summary>Owners, admins and platform admins: everything the organization's administrators may do.</summary>
    protected bool IsAdmin => request.Role is UserRole.Owner or UserRole.Admin or UserRole.PlatformAdmin;

    /// <summary>Owners, admins, managers and platform admins; for work managers may do for their own store.</summary>
    protected void EnsureStaff()
    {
        if (!IsManager && !IsPlatform)
        {
            throw new DomainError(ErrorCodes.Forbidden, "Access denied.");
        }
    }

    /// <summary>Owners, admins and platform admins only; everyone else gets <c>FORBIDDEN</c>.</summary>
    protected void EnsureAdmin()
    {
        if (!IsAdmin)
        {
            throw new DomainError(ErrorCodes.Forbidden, "Access denied.");
        }
    }

    /// <summary>
    /// The store a report or list is limited to: owners and admins may ask for one store or all of them (null),
    /// managers and cashiers always work at one store, their own unless they name another they may use.
    /// </summary>
    protected async Task<Guid?> ScopedStoreIdAsync(Guid? storeId, CancellationToken ct)
    {
        if (IsAdmin && storeId is null)
        {
            return null;
        }
        return (await StoreAccessAsync(storeId ?? await OwnStoreIdAsync(ct), ct)).Id;
    }

    /// <summary>The store as the caller may use it; a missing, foreign or out-of-scope store is the same answer for the caller.</summary>
    protected async Task<Location> StoreAccessAsync(Guid storeId, CancellationToken ct)
    {
        try
        {
            return IsPlatform
                ? await uow.OrganizationRepository.FindLocationAsync(x => x.Id == storeId && x.OrganizationId == OrgId, ct) ?? throw PosException.Missing()
                : await LocationAsync(storeId, ct);
        }
        catch (PosException failure) when (failure.StatusCode == HttpForbidden)
        {
            throw new DomainError(ErrorCodes.ForbiddenStore, "You can only do this for your own store.");
        }
        catch (PosException failure) when (failure.StatusCode == HttpNotFound)
        {
            throw new DomainError(ErrorCodes.NotFound, "Store not found.");
        }
    }

    protected async Task<Location> ActiveStoreAsync(Guid storeId, CancellationToken ct)
    {
        var store = await StoreAccessAsync(storeId, ct);
        return store.IsActive ? store : throw new DomainError(ErrorCodes.NotFound, "Store not found.");
    }

    /// <summary>The store the caller works at: a manager's selected store, a cashier's only store.</summary>
    protected async Task<Guid> OwnStoreIdAsync(CancellationToken ct)
    {
        var user = await uow.UserRepository.FindUserAsync(x => x.Id == ActorId && x.OrganizationId == OrgId && x.IsActive, ct, false)
            ?? throw new DomainError(ErrorCodes.Forbidden, "Access denied.");
        Guid? own = null;
        if (request.Role == UserRole.Manager)
        {
            var session = await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked, ct, false);
            own = session?.SelectedStoreId;
        }
        else if (user.Locations.Count == 1)
        {
            own = user.Locations.Single().LocationId;
        }
        return own ?? throw new DomainError(ErrorCodes.ValidationError, "store_id is required.");
    }
}

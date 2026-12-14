using System.Text.Json;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;

namespace UnifiedPOS.Application.Services
{
    public abstract class ServiceBase(IUnitOfWork uow, IRequestContext request)
    {
        protected readonly IUnitOfWork uow = uow;
        protected readonly IRequestContext request = request;
        protected Guid OrgId => request.OrganizationId;
        protected Guid ActorId => request.UserId;
        protected bool IsManager => request.Role is UserRole.Owner or UserRole.Admin or UserRole.Manager;
        protected void RequireManager() { if (!IsManager) throw PosException.Forbidden(); }
        protected void RequireAdmin() { if (request.Role is not (UserRole.Owner or UserRole.Admin)) throw PosException.Forbidden(); }
        protected async Task<Location> LocationAsync(Guid id, CancellationToken ct)
        {
            var location = await uow.OrganizationRepository.FindLocationAsync(x => x.Id == id && x.OrganizationId == OrgId, ct) ?? throw PosException.Missing();
            if (request.Role is UserRole.Owner or UserRole.Admin) return location;
            var user = await uow.UserRepository.FindUserAsync(x => x.Id == ActorId && x.OrganizationId == OrgId && x.IsActive, ct) ?? throw PosException.Forbidden();
            if (!user.Locations.Any(x => x.LocationId == id)) throw PosException.Forbidden();
            if (request.Role == UserRole.Manager)
            {
                var session = await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, ct, false);
                if (session?.SelectedStoreId != id) throw PosException.Forbidden();
            }
            if (request.Role == UserRole.PlatformAdmin) throw PosException.Forbidden();
            return location;
        }
        protected async Task<Register> RegisterAsync(Guid id, CancellationToken ct)
        {
            var register = await uow.OrganizationRepository.FindRegisterAsync(x => x.Id == id, ct) ?? throw PosException.Missing();
            await LocationAsync(register.LocationId, ct);
            if (request.Role == UserRole.Cashier)
            {
                var user = await uow.UserRepository.FindUserAsync(x => x.Id == ActorId && x.OrganizationId == OrgId && x.IsActive, ct) ?? throw PosException.Forbidden();
                if (request.RegisterId != id || !user.Registers.Any(x => x.RegisterId == id) || !register.IsActive)
                    throw PosException.Forbidden();
            }
            if (request.RegisterId.HasValue && request.RegisterId != id) throw PosException.Forbidden();
            return register;
        }
        protected async Task<Shift> ShiftAsync(Guid id, CancellationToken ct, bool requireOpen = true)
        {
            var shift = await uow.RegisterRepository.FindShiftAsync(x => x.Id == id, ct) ?? throw PosException.Missing();
            var register = await RegisterAsync(shift.RegisterId, ct);
            var location = await LocationAsync(register.LocationId, ct);
            if (!IsManager && shift.CashierId != ActorId) throw PosException.Forbidden();
            if (requireOpen && (shift.ClosedOn.HasValue || !register.IsActive || !location.IsActive))
                throw PosException.Conflict("Shift, register and location must be active.");
            return shift;
        }
        protected async Task EnsureCustomerAsync(Guid? id, CancellationToken ct)
        {
            if (id.HasValue && !await uow.CustomerRepository.AnyCustomersAsync(x => x.Id == id && x.OrganizationId == OrgId && x.DeletedOn == null, ct)) throw PosException.Missing();
        }
        protected void Audit(string action, Guid id, Guid? locationId = null, string? reason = null) => uow.AuditRepository.AddAuditEvent(new AuditEvent
        {
            OrganizationId = OrgId, LocationId = locationId, ActorId = ActorId, Action = action, EntityId = id, Reason = reason
        });
        protected Task<ResponseMessage> MutateAsync<T>(string action, string key, T payload, Func<Task<object?>> execute, CancellationToken ct)
        {
            if (!Guid.TryParse(key, out var operationId) || operationId == Guid.Empty) throw PosException.Invalid("Idempotency-Key must be a non-empty UUID.");
            var operationKey = action + ":" + operationId.ToString("N");
            var hash = OperationHash.Of(payload);
            return uow.ExecuteAsync(async () =>
            {
                var scopedHash = hash;
                if (action.StartsWith("Alpha.", StringComparison.Ordinal) || action is "Product.Review" or "Register.Save")
                {
                    var actor = await uow.UserRepository.FindUserAsync(x => x.Id == ActorId && x.OrganizationId == OrgId && x.IsActive && x.Role == request.Role, ct, false) ?? throw PosException.Forbidden();
                    var session = await uow.UserRepository.FindSessionAsync(x => x.Id == request.SessionId && x.UserId == ActorId && !x.Revoked && x.ExpiresOn > DateTime.UtcNow, ct, false) ?? throw new PosException(401, "Session expired or revoked.");
                    if (actor.Role == UserRole.Manager && action != "Alpha.Store.Select")
                    {
                        if (session.SelectedStoreId is not Guid selected || !actor.Locations.Any(x => x.LocationId == selected)
                            || (await uow.OrganizationRepository.FindLocationAsync(x => x.Id == selected && x.OrganizationId == OrgId && x.IsActive, ct, false)) == null)
                            throw PosException.Forbidden();
                    }
                    Guid[] activeRegisters = [];
                    if (actor.Role == UserRole.Cashier)
                    {
                        if (actor.Locations.Count != 1) throw PosException.Forbidden();
                        var storeId = actor.Locations.Single().LocationId;
                        var store = await uow.OrganizationRepository.FindLocationAsync(x => x.Id == storeId && x.OrganizationId == OrgId && x.IsActive, ct, false);
                        if (store == null) throw PosException.Forbidden();
                        var registerIds = actor.Registers.Select(x => x.RegisterId).ToArray();
                        activeRegisters = (await uow.OrganizationRepository.ListRegistersAsync(x => registerIds.Contains(x.Id) && x.LocationId == storeId && x.IsActive, ct)).Select(x => x.Id).Order().ToArray();
                    }
                    scopedHash = OperationHash.Of(new { hash, actor.Role, Stores = actor.Locations.Select(x => x.LocationId).Order().ToArray(), Registers = actor.Registers.Select(x => x.RegisterId).Order().ToArray(), activeRegisters,
                        SelectedStore = action == "Alpha.Store.Select" ? null : session.SelectedStoreId, SelectionSession = action == "Alpha.Store.Select" ? session.Id : (Guid?)null });
                }
                var existing = await uow.OperationRepository.FindOperationAsync(x => x.OrganizationId == OrgId && x.ActorId == ActorId && x.Key == operationKey, ct);
                if (existing != null)
                {
                    if (existing.PayloadHash != scopedHash) throw PosException.Conflict("Idempotency key was already used with a different payload.");
                    return JsonSerializer.Deserialize<ResponseMessage>(existing.ResponseJson)!;
                }
                var result = ResponseMessage.Ok(await execute());
                uow.OperationRepository.AddOperation(new Operation { OrganizationId = OrgId, ActorId = ActorId, Key = operationKey, PayloadHash = scopedHash, ResponseJson = JsonSerializer.Serialize(result) });
                return result;
            }, ct);
        }
    }
}

using UnifiedPOS.Application.Interfaces.ServiceInterface;
using Microsoft.AspNetCore.Identity;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AuthDTO;

namespace UnifiedPOS.Application.Services
{
    public class UserService(IUnitOfWork uow, IRequestContext request, IPasswordHasher<User> hasher, IAlphaService alpha) : ServiceBase(uow, request), IUserService
    {
        public async Task<ResponseMessage> GetAllUsersAsync(Pagination page, CancellationToken ct)
        {
            RequireAdmin();
            return ResponseMessage.Ok(await uow.UserRepository.PageUsersAsync(x => x.OrganizationId == OrgId && (page.SearchString == null || x.UserName.Contains(page.SearchString)),
                x => new UserResponse(x.Id, x.UserName, x.Role, x.IsActive, x.Locations.Select(l => l.LocationId).ToArray(), x.Registers.Select(r => r.RegisterId).ToArray()), page, ct));
        }
        public Task<ResponseMessage> AddUserAsync(UserRequest model, string key, CancellationToken ct) => MutateAsync("User.Create", key, new { model.UserName, model.Role, model.LocationIds, Credential = OperationHash.Credential(model.Password, key, ActorId) }, async () =>
        {
            RequireAdmin();
            if (model.Role != UserRole.Manager) throw PosException.Forbidden();
            var ids = model.LocationIds.Distinct().ToArray();
            await ValidateLocationsAsync(ids, ct);
            var user = new User { OrganizationId = OrgId, UserName = model.UserName.Trim(), NormalizedUserName = model.UserName.Trim().ToUpperInvariant(), Role = model.Role };
            if (await uow.UserRepository.AnyUsersAsync(x => x.NormalizedUserName == user.NormalizedUserName, ct)) throw PosException.Conflict("User name already exists.");
            user.PasswordHash = hasher.HashPassword(user, model.Password);
            user.Locations = ids.Select(id => new UserLocation { UserId = user.Id, LocationId = id }).ToList();
            uow.UserRepository.AddUser(user);
            Audit("User.Created", user.Id);
            return new UserResponse(user.Id, user.UserName, user.Role, user.IsActive, ids, []);
        }, ct);
        private async Task ValidateLocationsAsync(Guid[] ids, CancellationToken ct)
        {
            var locations = await uow.OrganizationRepository.ListLocationsAsync(x => x.OrganizationId == OrgId && ids.Contains(x.Id), ct);
            if (locations.Count != ids.Length) throw PosException.Invalid("One or more locations are unavailable.");
        }
        public async Task<ResponseMessage> SetRegistersAsync(Guid id, RegistersRequest model, string key, CancellationToken ct)
        {
            if (request.Role != UserRole.Manager) throw PosException.Forbidden();
            var user = await uow.UserRepository.FindUserAsync(x => x.Id == id && x.OrganizationId == OrgId && x.Role == UserRole.Cashier, ct, false) ?? throw PosException.Missing();
            if (user.Locations.Count != 1) throw PosException.Conflict("Cashier must have one assigned store.");
            return await alpha.AssignAccountAsync(id, new DTOs.AlphaDTO.AssignmentInput { StoreIds = [user.Locations.Single().LocationId], RegisterIds = model.RegisterIds }, key, ct);
        }
        public Task<ResponseMessage> SetLocationsAsync(Guid id, LocationsRequest model, string key, CancellationToken ct) => MutateAsync("User.Locations", key, new { id, model }, async () =>
        {
            RequireAdmin();
            var user = await uow.UserRepository.FindUserAsync(x => x.Id == id && x.OrganizationId == OrgId, ct) ?? throw PosException.Missing();
            if (user.Role != UserRole.Manager) throw PosException.Forbidden();
            var ids = model.LocationIds.Distinct().ToArray();
            await ValidateLocationsAsync(ids, ct);
            var removed = user.Locations.Where(x => !ids.Contains(x.LocationId)).ToArray();
            foreach (var item in removed) user.Locations.Remove(item);
            foreach (var locationId in ids.Where(i => !user.Locations.Any(l => l.LocationId == i))) user.Locations.Add(new UserLocation { UserId = id, LocationId = locationId });
            var sessions = await uow.UserRepository.ListSessionsAsync(x => x.UserId == id && !x.Revoked, ct, true);
            foreach (var session in sessions) session.Revoked = true;
            Audit("User.LocationsChanged", id);
            return null;
        }, ct);
        public Task<ResponseMessage> ResetPinAsync(Guid id, ResetPinRequest model, string key, CancellationToken ct) => MutateAsync("User.PinReset", key, new { id, Credential = OperationHash.Credential(model.Pin, key, ActorId) }, async () =>
        {
            RequireAdmin();
            var user = await uow.UserRepository.FindUserAsync(x => x.Id == id && x.OrganizationId == OrgId, ct) ?? throw PosException.Missing();
            if (user.Role == UserRole.PlatformAdmin) throw PosException.Forbidden();
            if (request.Role == UserRole.Manager)
            {
                if (user.Role != UserRole.Cashier || user.Locations.Count == 0) throw PosException.Forbidden();
                foreach (var location in user.Locations) await LocationAsync(location.LocationId, ct);
            }
            else if (user.Role == UserRole.Owner && request.Role != UserRole.Owner) throw PosException.Forbidden();
            user.PinHash = hasher.HashPassword(user, model.Pin);
            user.FailedAttempts = 0;
            user.LockedUntil = null;
            var sessions = await uow.UserRepository.ListSessionsAsync(x => x.UserId == id && !x.Revoked, ct, true);
            foreach (var session in sessions) session.Revoked = true;
            Audit("User.PinReset", id);
            return null;
        }, ct);
    }
}

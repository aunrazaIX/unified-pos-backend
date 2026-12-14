using System.Text.RegularExpressions;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.InsightsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    private static readonly Regex AuditActionPattern = new(@"^[A-Za-z][A-Za-z.]{0,99}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    // Owner/Admin see the whole organization, a Manager only events of the selected store, PlatformAdmin reads; cashiers have no audit access.
    public async Task<ResponseMessage> AuditEventsAsync(Guid organizationId, AuditEventQuery query, Pagination page, CancellationToken ct)
    {
        if (request.Role is not (UserRole.PlatformAdmin or UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
        await OrganizationScopeAsync(organizationId, ct);
        var storeId = query.StoreId;
        if (request.Role == UserRole.Manager)
        {
            var selected = await SelectedStoreAsync(ct);
            if (storeId.HasValue && storeId != selected) throw PosException.Forbidden();
            storeId = selected;
        }
        if (storeId is Guid store) await StoreScopeAsync(organizationId, store, false, ct);
        if (query.From >= query.To) throw PosException.Invalid("from must be before to.");
        var action = string.IsNullOrWhiteSpace(query.Action) ? null : query.Action.Trim();
        if (action != null && !AuditActionPattern.IsMatch(action)) throw PosException.Invalid("action must be a dotted action-name prefix, for example Alpha.Discount.");
        DateTime? from = query.From?.ToUniversalTime(), to = query.To?.ToUniversalTime();
        Guid? actorId = query.ActorId, entityId = query.EntityId;
        return ResponseMessage.Ok(await Repository.AuditEventsAsync(x => x.OrganizationId == organizationId &&
            (storeId == null || x.LocationId == storeId) && (actorId == null || x.ActorId == actorId) && (entityId == null || x.EntityId == entityId) &&
            (from == null || x.CreatedOn >= from) && (to == null || x.CreatedOn < to) && (action == null || x.Action.StartsWith(action)), page, ct));
    }
}

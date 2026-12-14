using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public const string PayInMovement = "pay-in";
    public const string PayOutMovement = "pay-out";
    public const string DropMovement = "drop";
    private const int MaximumShiftSummaries = 100;

    private static string DisplayName(User user) => user.DisplayName == "" ? user.UserName : user.DisplayName;

    public Task<ResponseMessage> OpenShiftAsync(Guid registerId, OpenShiftInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Shift.Open", key, new { registerId, model }, async () =>
    {
        var (register, store, actor) = await CashierRegisterAsync(registerId, ct);
        if (model.OpeningFloatCents is < 0 or > MaximumMinor) throw PosException.Invalid("Opening float must be 0–10,000,000,000 minor units.");
        if (await Repository.AnyAsync<CashShift>(x => x.RegisterId == register.Id && x.ClosedOn == null, ct)) throw PosException.Conflict("This register already has an open shift.");
        var organization = await Repository.FindAsync<Organization>(x => x.Id == store.OrganizationId, ct) ?? throw PosException.Missing();
        var shift = new CashShift { OrganizationId = store.OrganizationId, StoreId = store.Id, RegisterId = register.Id, Currency = organization.Currency,
            OpenedBy = actor.Id, OpenedByName = DisplayName(actor), OpeningFloatCents = model.OpeningFloatCents };
        Repository.Add(shift);
        AuditOrganization(store.OrganizationId, "Alpha.Shift.Opened", shift.Id, store.Id);
        return MapShift(shift, new ShiftSales(shift.Id, 0, 0));
    }, ct);

    public async Task<ResponseMessage> CurrentShiftAsync(Guid registerId, CancellationToken ct)
    {
        var register = await Repository.FindAsync<Register>(x => x.Id == registerId, ct) ?? throw PosException.Missing();
        var store = await Repository.FindAsync<Location>(x => x.Id == register.LocationId, ct) ?? throw PosException.Missing();
        await ShiftReadScopeAsync(store, registerId, ct);
        var shift = await Repository.FindAsync<CashShift>(x => x.RegisterId == registerId && x.ClosedOn == null, ct);
        // No open shift is a normal state for a register, so it is returned as null rather than 404.
        return ResponseMessage.Ok(shift == null ? null : (await MapShiftsAsync([shift], ct)).Single());
    }

    public async Task<ResponseMessage> StoreShiftsAsync(Guid storeId, ShiftQuery query, Pagination page, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        await ShiftReadScopeAsync(store, query.RegisterId, ct);
        if (query.Status is not (null or "open" or "closed")) throw PosException.Invalid("Status must be open or closed.");
        var registers = request.Role == UserRole.Cashier ? (await ActorAsync(ct)).Registers.Select(x => x.RegisterId).ToArray() : null;
        var open = query.Status == "open"; var closed = query.Status == "closed";
        var rows = await Repository.PageAsync<CashShift, CashShift>(x => x.StoreId == storeId && (query.RegisterId == null || x.RegisterId == query.RegisterId) &&
            (registers == null || registers.Contains(x.RegisterId)) && (!open || x.ClosedOn == null) && (!closed || x.ClosedOn != null), x => x, page, ct);
        return ResponseMessage.Ok(new DataListResponse<ShiftView>(await MapShiftsAsync(rows.Items, ct), rows.TotalCount, rows.CurrentPage, rows.PageSize));
    }

    public async Task<ResponseMessage> ShiftAsync(Guid id, CancellationToken ct)
    {
        var shift = await Repository.FindAsync<CashShift>(x => x.Id == id, ct) ?? throw PosException.Missing();
        var store = await Repository.FindAsync<Location>(x => x.Id == shift.StoreId, ct) ?? throw PosException.Missing();
        await ShiftReadScopeAsync(store, shift.RegisterId, ct);
        return ResponseMessage.Ok((await MapShiftsAsync([shift], ct)).Single());
    }

    public async Task<ResponseMessage> CashMovementsAsync(Guid shiftId, Pagination page, CancellationToken ct)
    {
        var shift = await Repository.FindAsync<CashShift>(x => x.Id == shiftId, ct) ?? throw PosException.Missing();
        var store = await Repository.FindAsync<Location>(x => x.Id == shift.StoreId, ct) ?? throw PosException.Missing();
        await ShiftReadScopeAsync(store, shift.RegisterId, ct);
        return ResponseMessage.Ok(await Repository.PageAsync<CashMovement, CashMovementView>(x => x.ShiftId == shiftId,
            x => new CashMovementView(x.Id, x.ShiftId, x.Type, x.AmountCents, x.Reason, x.ActorId, x.ActorName, x.CreatedOn), page, ct));
    }

    public Task<ResponseMessage> AddCashMovementAsync(Guid shiftId, CashMovementInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Shift.Movement", key, new { shiftId, model }, async () =>
    {
        var (shift, actor) = await OperableShiftAsync(shiftId, model.ExpectedRevision, allowOrganizationAdmin: false, ct);
        var reason = model.Reason?.Trim() ?? "";
        if (reason.Length is < 1 or > 200) throw PosException.Invalid("A reason of 1–200 characters is required.");
        if (model.AmountCents is < 1 or > MaximumMinor) throw PosException.Invalid("Amount must be 1–10,000,000,000 minor units.");
        switch (model.Type)
        {
            case PayInMovement: shift.PayInsCents = checked(shift.PayInsCents + model.AmountCents); break;
            case PayOutMovement or DropMovement:
                // Cash leaving the drawer can never exceed what the drawer should hold.
                if (model.AmountCents > await ExpectedCashAsync(shift, ct)) throw PosException.Conflict("Amount exceeds the cash expected in the drawer.");
                if (model.Type == PayOutMovement) shift.PayOutsCents = checked(shift.PayOutsCents + model.AmountCents);
                else shift.DropsCents = checked(shift.DropsCents + model.AmountCents);
                break;
            default: throw PosException.Invalid("Type must be pay-in, pay-out or drop.");
        }
        shift.Revision++;
        shift.ModifiedOn = DateTime.UtcNow;
        Repository.Add(new CashMovement { OrganizationId = shift.OrganizationId, StoreId = shift.StoreId, ShiftId = shift.Id, Type = model.Type, AmountCents = model.AmountCents,
            Reason = reason, ActorId = actor.Id, ActorName = DisplayName(actor) });
        AuditOrganization(shift.OrganizationId, "Alpha.Shift.CashMovement", shift.Id, shift.StoreId, model.Type);
        return (await MapShiftsAsync([shift], ct)).Single();
    }, ct);

    public Task<ResponseMessage> CloseShiftAsync(Guid shiftId, CloseShiftInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Shift.Close", key, new { shiftId, model }, async () =>
    {
        var (shift, actor) = await OperableShiftAsync(shiftId, model.ExpectedRevision, allowOrganizationAdmin: true, ct);
        if (model.CountedCashCents is < 0 or > MaximumMinor) throw PosException.Invalid("Counted cash must be 0–10,000,000,000 minor units.");
        var note = model.Note?.Trim() ?? "";
        if (note.Length > 500) throw PosException.Invalid("Note must be at most 500 characters.");
        var sales = await ShiftSalesAsync(shift.Id, ct);
        shift.SalesCount = sales.SalesCount;
        shift.CashSalesCents = sales.CashSalesCents;
        shift.ExpectedCashCents = ExpectedCash(shift, sales.CashSalesCents);
        shift.CountedCashCents = model.CountedCashCents;
        shift.VarianceCents = model.CountedCashCents - shift.ExpectedCashCents;
        shift.CloseNote = note;
        shift.ClosedOn = DateTime.UtcNow;
        shift.ClosedBy = actor.Id;
        shift.ClosedByName = DisplayName(actor);
        shift.Revision++;
        shift.ModifiedOn = shift.ClosedOn.Value;
        AuditOrganization(shift.OrganizationId, "Alpha.Shift.Closed", shift.Id, shift.StoreId);
        return MapShift(shift, sales);
    }, ct);

    // Cashiers operate their assigned register's drawer; the selected-store Manager may also act, and Owner/Admin may only close.
    private async Task<(CashShift Shift, User Actor)> OperableShiftAsync(Guid shiftId, long expectedRevision, bool allowOrganizationAdmin, CancellationToken ct)
    {
        var shift = await Repository.FindAsync<CashShift>(x => x.Id == shiftId, ct) ?? throw PosException.Missing();
        User actor;
        if (request.Role == UserRole.Cashier) actor = (await CashierRegisterAsync(shift.RegisterId, ct)).Actor;
        else if (request.Role == UserRole.Manager || (allowOrganizationAdmin && OrganizationAdmin))
        {
            await StoreScopeAsync(shift.OrganizationId, shift.StoreId, true, ct);
            actor = await ActorAsync(ct);
        }
        else throw PosException.Forbidden();
        if (shift.ClosedOn.HasValue) throw PosException.Conflict("Closed shifts are immutable.");
        if (shift.Revision != expectedRevision) throw PosException.Conflict("Shift revision is stale. Reload before continuing.");
        return (shift, actor);
    }

    private async Task ShiftReadScopeAsync(Location store, Guid? registerId, CancellationToken ct)
    {
        await StoreScopeAsync(store.OrganizationId, store.Id, false, ct);
        if (registerId.HasValue && !await Repository.AnyAsync<Register>(x => x.Id == registerId && x.LocationId == store.Id, ct)) throw PosException.Missing();
        if (request.Role == UserRole.Cashier && registerId.HasValue && !(await ActorAsync(ct)).Registers.Any(x => x.RegisterId == registerId)) throw PosException.Forbidden();
    }

    private async Task<ShiftSales> ShiftSalesAsync(Guid shiftId, CancellationToken ct) =>
        (await Repository.ShiftSalesAsync([shiftId], ct)).SingleOrDefault() ?? new ShiftSales(shiftId, 0, 0);

    private async Task<long> ExpectedCashAsync(CashShift shift, CancellationToken ct) => ExpectedCash(shift, (await ShiftSalesAsync(shift.Id, ct)).CashSalesCents);

    // Recorded cash tenders replace the planned split at completion, so PlannedCashCents is the cash that entered the drawer.
    private static long ExpectedCash(CashShift shift, long cashSalesCents) =>
        checked(shift.OpeningFloatCents + cashSalesCents + shift.PayInsCents - shift.PayOutsCents - shift.DropsCents);

    private async Task<ShiftView[]> MapShiftsAsync(IReadOnlyList<CashShift> shifts, CancellationToken ct)
    {
        var openIds = shifts.Where(x => !x.ClosedOn.HasValue).Select(x => x.Id).Take(MaximumShiftSummaries).ToArray();
        var sales = openIds.Length == 0 ? [] : (await Repository.ShiftSalesAsync(openIds, ct)).ToDictionary(x => x.ShiftId);
        return shifts.Select(x => MapShift(x, x.ClosedOn.HasValue ? new ShiftSales(x.Id, x.SalesCount ?? 0, x.CashSalesCents ?? 0)
            : sales.GetValueOrDefault(x.Id) ?? new ShiftSales(x.Id, 0, 0))).ToArray();
    }

    private static ShiftView MapShift(CashShift x, ShiftSales sales) => new(x.Id, x.OrganizationId, x.StoreId, x.RegisterId, x.Currency, x.ClosedOn.HasValue ? "closed" : "open",
        x.OpenedBy, x.OpenedByName, x.CreatedOn, x.OpeningFloatCents, sales.SalesCount, sales.CashSalesCents, x.PayInsCents, x.PayOutsCents, x.DropsCents,
        x.ExpectedCashCents ?? ExpectedCash(x, sales.CashSalesCents), x.CountedCashCents, x.VarianceCents, x.ClosedOn, x.ClosedBy, x.ClosedByName, x.CloseNote, x.Revision);
}

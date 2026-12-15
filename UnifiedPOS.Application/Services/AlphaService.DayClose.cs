using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public const string ReceiptNotice = "Not a fiscal receipt. Card tenders were taken on a separate terminal; this system processed no payment.";
    private const int MaximumDayCloseShifts = 1000;

    public Task<ResponseMessage> CreateDayCloseAsync(Guid storeId, DayCloseInput model, string key, CancellationToken ct) => MutateAsync("Alpha.DayClose.Create", key, new { storeId, model }, async () =>
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        if (request.Role is not (UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
        await StoreScopeAsync(store.OrganizationId, storeId, true, ct);
        if (model.BusinessDate is not DateOnly date) throw PosException.Invalid("businessDate is required (yyyy-MM-dd).");
        var note = model.Note?.Trim() ?? "";
        if (note.Length > 500) throw PosException.Invalid("Note must be at most 500 characters.");

        var zone = StoreTimeZone(store);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        if (date > today) throw PosException.Invalid("A future business day cannot be closed.");
        if (await Repository.AnyAsync<StoreDayClose>(x => x.StoreId == storeId && x.BusinessDate == date, ct)) throw PosException.Conflict("This business day is already closed.");
        if (await Repository.AnyAsync<CashShift>(x => x.StoreId == storeId && x.ClosedOn == null, ct)) throw PosException.Conflict("Close every open shift in this store before the day close.");

        var (start, end) = BusinessDayWindow(date, zone);
        // Closing the current day ends it now; completion is refused afterwards for the same business date.
        if (end > DateTime.UtcNow) end = DateTime.UtcNow;
        var totals = await Repository.CompletedTotalsAsync(x => x.StoreId == storeId && x.CompletedOn >= start && x.CompletedOn < end, ct);
        var variances = await Repository.ListAsync<CashShift, long>(x => x.StoreId == storeId && x.ClosedOn >= start && x.ClosedOn < end, x => x.VarianceCents ?? 0, MaximumDayCloseShifts, ct);
        var actor = await ActorAsync(ct);
        var close = new StoreDayClose { OrganizationId = store.OrganizationId, StoreId = storeId, BusinessDate = date, TimeZoneId = zone.Id, WindowStartUtc = start, WindowEndUtc = end,
            ClosedBy = actor.Id, ClosedByName = DisplayName(actor), ShiftCount = variances.Count, ShiftVarianceCents = variances.Aggregate(0L, (sum, x) => checked(sum + x)), Note = note };
        foreach (var total in totals)
            close.Totals.Add(new StoreDayCloseTotal { DayCloseId = close.Id, Currency = total.Currency, SalesCount = total.SalesCount, TotalCents = total.TotalCents,
                TaxCents = total.TaxCents, CashCents = total.CashCents, CardCents = total.CardCents });
        Repository.Add(close);
        AuditOrganization(store.OrganizationId, "Alpha.DayClose.Created", close.Id, storeId);
        return MapDayClose(close);
    }, ct);

    public async Task<ResponseMessage> DayClosesAsync(Guid storeId, Pagination page, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        await StoreScopeAsync(store.OrganizationId, storeId, false, ct);
        var rows = await Repository.DayClosesAsync(storeId, page, ct);
        return ResponseMessage.Ok(new DataListResponse<DayCloseView>(rows.Items.Select(MapDayClose).ToList(), rows.TotalCount, rows.CurrentPage, rows.PageSize));
    }

    public async Task<ResponseMessage> ReceiptSettingsAsync(Guid storeId, CancellationToken ct)
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        await StoreScopeAsync(store.OrganizationId, storeId, false, ct);
        return ResponseMessage.Ok(MapReceiptSettings(store));
    }

    public Task<ResponseMessage> SaveReceiptSettingsAsync(Guid storeId, ReceiptSettingsInput model, string key, CancellationToken ct) => MutateAsync("Alpha.ReceiptSettings.Save", key, new { storeId, model }, async () =>
    {
        var store = await Repository.FindAsync<Location>(x => x.Id == storeId, ct) ?? throw PosException.Missing();
        await StoreScopeAsync(store.OrganizationId, storeId, true, ct);
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        if (store.ReceiptSettingsRevision != model.ExpectedRevision) throw PosException.Conflict("Receipt settings revision is stale. Reload before saving.");
        var header = model.Header?.Trim() ?? ""; var footer = model.Footer?.Trim() ?? "";
        if (header.Length > 500 || footer.Length > 500) throw PosException.Invalid("Header and footer must be at most 500 characters.");
        store.ReceiptHeader = header;
        store.ReceiptFooter = footer;
        store.ShowTaxBreakdown = model.ShowTaxBreakdown;
        store.ReceiptSettingsRevision++;
        AuditOrganization(store.OrganizationId, "Alpha.ReceiptSettings.Saved", storeId, storeId);
        return MapReceiptSettings(store);
    }, ct);

    public async Task<ResponseMessage> ReceiptAsync(Guid saleId, CancellationToken ct)
    {
        var sale = await DraftAsync(saleId, false, ct);
        if (!sale.CompletedOn.HasValue) throw PosException.Conflict("Receipts exist only for completed sales.");
        var store = await Repository.FindAsync<Location>(x => x.Id == sale.StoreId, ct) ?? throw PosException.Missing();
        var lines = sale.Lines.OrderBy(x => x.Name).ThenBy(x => x.Sku)
            .Select(x => new ReceiptLineView(x.ProductId, x.Name, x.Sku, x.Quantity, x.UnitPriceCents, checked(x.UnitPriceCents * x.Quantity), x.PriceSource)).ToArray();
        var tenders = sale.Tenders.OrderBy(x => x.Sequence).Select(x => new TenderView(x.Method, x.AmountCents, x.CashReceivedCents, x.ChangeCents)).ToArray();
        return ResponseMessage.Ok(new ReceiptView(sale.Id, sale.ReceiptNumber,
            new ReceiptStoreView(store.Id, store.Name, store.Address, store.City, store.Region, store.PostalCode, store.Country, store.ReceiptHeader, store.ReceiptFooter),
            sale.CompletedOn.Value, StoreTimeZone(store).Id, sale.CashierName, sale.RegisterName, sale.Currency, lines, sale.SubtotalCents,
            store.ShowTaxBreakdown ? sale.TaxAmountCents : null, sale.TaxEnabled, sale.TaxRateBasisPoints, sale.TaxMode, sale.TotalCents, tenders, sale.ChangeDueCents,
            sale.PaymentStatus, ReceiptNotice, sale.CustomerName, sale.DiscountCents, MapDiscounts(sale.Discounts)));
    }

    // Completion binds the sale to the register's open drawer, refuses closed business days and allocates the store receipt number.
    private async Task AttachCompletionAsync(CheckoutDraft draft, Location store, CancellationToken ct)
    {
        var shift = await Repository.FindAsync<CashShift>(x => x.RegisterId == draft.RegisterId && x.ClosedOn == null, ct)
            ?? throw PosException.Conflict("Open a shift on this register before completing sales.");
        if (shift.Currency != draft.Currency) throw PosException.Invalid($"The drawer holds {shift.Currency}; complete {draft.Currency} sales on a matching drawer.");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, StoreTimeZone(store)));
        if (await Repository.AnyAsync<StoreDayClose>(x => x.StoreId == store.Id && x.BusinessDate == today, ct)) throw PosException.Conflict("This store's business day is already closed.");
        var counter = await Repository.FindAsync<StoreReceiptCounter>(x => x.StoreId == store.Id, ct);
        if (counter == null) { counter = new StoreReceiptCounter { StoreId = store.Id }; Repository.Add(counter); }
        counter.LastNumber++;
        await DecrementStockAsync(draft, ct);
        await SnapshotReportingAsync(draft, ct);
        draft.ShiftId = shift.Id;
        draft.ReceiptNumber = counter.LastNumber;
    }

    // Cost is taken from the catalog at completion; a cost in another currency is unknown rather than converted.
    private async Task SnapshotReportingAsync(CheckoutDraft draft, CancellationToken ct)
    {
        var ids = draft.Lines.Select(x => x.ProductId).ToArray();
        var costs = (await Repository.ListAsync<Product, ProductCost>(x => ids.Contains(x.Id), x => new ProductCost(x.Id, x.CostCents, x.Currency), MaximumCartLines, ct))
            .ToDictionary(x => x.Id);
        foreach (var line in draft.Lines)
            line.UnitCostCents = costs.TryGetValue(line.ProductId, out var cost) && cost.Currency == draft.Currency ? cost.CostCents : null;
        draft.LineCount = draft.Lines.Count;
        draft.UncostedLineCount = draft.Lines.Count(x => x.UnitCostCents == null);
        draft.CostCents = draft.Lines.Where(x => x.UnitCostCents != null).Aggregate(0L, (sum, x) => checked(sum + checked(x.UnitCostCents!.Value * x.Quantity)));
        // Drafts are created with their first lines, so creation time is when checkout started.
        draft.CheckoutSeconds = (int)Math.Clamp((DateTime.UtcNow - draft.CreatedOn).TotalSeconds, 0, int.MaxValue);
    }

    private sealed record ProductCost(Guid Id, long? CostCents, string? Currency);

    private static TimeZoneInfo StoreTimeZone(Location store) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(store.TimeZoneId, out var zone) ? zone : TimeZoneInfo.Utc;

    private static (DateTime Start, DateTime End) BusinessDayWindow(DateOnly date, TimeZoneInfo zone) =>
        (LocalMidnightUtc(date, zone), LocalMidnightUtc(date.AddDays(1), zone));

    private static DateTime LocalMidnightUtc(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        // A daylight-saving gap can skip midnight; the day then starts at the first valid local time.
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(30);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    private static ReceiptSettingsView MapReceiptSettings(Location x) => new(x.Id, x.ReceiptHeader, x.ReceiptFooter, x.ShowTaxBreakdown, x.ReceiptSettingsRevision);

    private static DayCloseView MapDayClose(StoreDayClose x) => new(x.Id, x.StoreId, x.BusinessDate, x.TimeZoneId, x.WindowStartUtc, x.WindowEndUtc, x.ClosedBy, x.ClosedByName,
        x.CreatedOn, x.ShiftCount, x.ShiftVarianceCents, x.Note, x.Totals.OrderBy(t => t.Currency).Select(t => new DayCloseTotalView(t.Currency, t.SalesCount, t.TotalCents, t.TaxCents, t.CashCents, t.CardCents)).ToArray());
}

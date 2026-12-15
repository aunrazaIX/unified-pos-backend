using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public const string RefundKind = "refund";
    public const string VoidKind = "void";
    public const string RefundStockReason = "refund";
    public const string VoidStockReason = "void";
    private const string RefundNotice = "Not a fiscal document. Card refunds are made on a separate terminal; this system processed no payment.";

    private sealed record RefundContext(CheckoutDraft Sale, Location Store, List<AlphaRefund> Refunds, Dictionary<Guid, int> RefundedQuantities);

    public async Task<ResponseMessage> RefundableReceiptAsync(Guid storeId, long receiptNumber, CancellationToken ct)
    {
        if (request.Role is not (UserRole.Cashier or UserRole.Manager or UserRole.Admin or UserRole.Owner)) throw PosException.Forbidden();
        if (receiptNumber <= 0) throw PosException.Invalid("Receipt number must be positive.");
        await StoreScopeAsync(OrgId, storeId, false, ct);
        var match = await Repository.FindAsync<CheckoutDraft>(x => x.OrganizationId == OrgId && x.StoreId == storeId && x.ReceiptNumber == receiptNumber && x.CompletedOn != null && x.DeletedOn == null, ct)
            ?? throw PosException.Missing();
        var sale = await Repository.FindDraftAsync(match.Id, ct) ?? throw PosException.Missing();
        var refunds = await RefundsWithLinesAsync(sale.Id, ct);
        return ResponseMessage.Ok(BuildSaleRefunds(sale, refunds, RefundedQuantities(refunds)));
    }

    public async Task<ResponseMessage> SaleRefundsAsync(Guid saleId, CancellationToken ct)
    {
        var sale = await DraftAsync(saleId, false, ct);
        if (!sale.CompletedOn.HasValue) throw PosException.Conflict("Only completed sales have refunds.");
        var refunds = await RefundsWithLinesAsync(saleId, ct);
        return ResponseMessage.Ok(BuildSaleRefunds(sale, refunds, RefundedQuantities(refunds)));
    }

    public Task<ResponseMessage> RefundSaleAsync(Guid saleId, RefundInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Sale.Refund", key, new { saleId, model }, async () =>
    {
        var context = await RefundableSaleAsync(saleId, model.ExpectedRevision, ct);
        return await RecordRequestedRefundAsync(context, model, ct);
    }, ct);

    public Task<ResponseMessage> RefundReceiptSaleAsync(Guid storeId, long receiptNumber, RefundInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Receipt.Refund", key, new { storeId, receiptNumber, model }, async () =>
    {
        if (request.Role != UserRole.Cashier) throw PosException.Forbidden();
        if (receiptNumber <= 0) throw PosException.Invalid("Receipt number must be positive.");
        var store = await StoreScopeAsync(OrgId, storeId, false, ct);
        var match = await Repository.FindAsync<CheckoutDraft>(x => x.OrganizationId == OrgId && x.StoreId == storeId && x.ReceiptNumber == receiptNumber && x.CompletedOn != null && x.DeletedOn == null, ct) ?? throw PosException.Missing();
        var sale = await Repository.FindDraftAsync(match.Id, ct) ?? throw PosException.Missing();
        var refunds = await RefundsWithLinesAsync(sale.Id, ct);
        if (refunds.Any(x => x.Kind == VoidKind)) throw PosException.Conflict("This sale was voided.");
        if (refunds.Count != model.ExpectedRevision) throw PosException.Conflict("Refunds changed since you loaded this sale. Reload before refunding.");
        return await RecordRequestedRefundAsync(new(sale, store, refunds, RefundedQuantities(refunds)), model, ct);
    }, ct);

    private async Task<RefundView> RecordRequestedRefundAsync(RefundContext context, RefundInput model, CancellationToken ct)
    {
        var reason = RefundReason(model.Reason);
        if (model.Lines == null || model.Lines.Length is < 1 or > MaximumCartLines || model.Lines.Select(x => x.LineId).Distinct().Count() != model.Lines.Length)
            throw PosException.Invalid("Refund 1–100 distinct sale lines.");
        var lines = context.Sale.Lines.ToDictionary(x => x.Id);
        var requested = new List<(CheckoutDraftLine Line, int Quantity)>();
        foreach (var input in model.Lines)
        {
            if (!lines.TryGetValue(input.LineId, out var line)) throw PosException.Invalid("A refund line does not belong to this sale.");
            var remaining = line.Quantity - context.RefundedQuantities.GetValueOrDefault(line.Id);
            if (input.Quantity < 1 || input.Quantity > remaining) throw PosException.Invalid($"Refund quantity for {line.Name} must be 1–{remaining}.");
            requested.Add((line, input.Quantity));
        }
        return await RecordRefundAsync(context, RefundKind, requested, reason, model.Method, ct);
    }

    public Task<ResponseMessage> VoidSaleAsync(Guid saleId, VoidInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Sale.Void", key, new { saleId, model }, async () =>
    {
        var context = await RefundableSaleAsync(saleId, model.ExpectedRevision, ct);
        if (context.Refunds.Count > 0) throw PosException.Conflict("This sale already has refunds; refund the remaining lines instead of voiding.");
        var all = context.Sale.Lines.Select(x => (x, x.Quantity)).ToList();
        return await RecordRefundAsync(context, VoidKind, all, RefundReason(model.Reason), model.Method, ct);
    }, ct);

    public async Task<ResponseMessage> RefundReceiptAsync(Guid refundId, CancellationToken ct)
    {
        var refund = await Repository.FindAsync<AlphaRefund>(x => x.Id == refundId, ct) ?? throw PosException.Missing();
        var sale = await DraftAsync(refund.SaleId, false, ct);
        var store = await Repository.FindAsync<Location>(x => x.Id == refund.StoreId, ct) ?? throw PosException.Missing();
        var lines = await Repository.ListAsync<AlphaRefundLine, AlphaRefundLine>(x => x.RefundId == refundId, x => x, MaximumCartLines, ct);
        return ResponseMessage.Ok(new RefundReceiptView(refund.Id, refund.Kind, refund.ReceiptNumber, sale.Id, sale.ReceiptNumber,
            new ReceiptStoreView(store.Id, store.Name, store.Address, store.City, store.Region, store.PostalCode, store.Country, store.ReceiptHeader, store.ReceiptFooter),
            refund.CreatedOn, StoreTimeZone(store).Id, refund.Currency, lines.OrderBy(x => x.Name).Select(MapRefundLine).ToArray(), refund.AmountCents, refund.TaxCents,
            refund.Method, refund.Reason, RefundNotice));
    }

    // Managers of the sale's store and organization administrators refund; PlatformAdmin and cashiers never move money.
    private async Task<RefundContext> RefundableSaleAsync(Guid saleId, long expectedRevision, CancellationToken ct)
    {
        if (request.Role is not (UserRole.Owner or UserRole.Admin or UserRole.Manager)) throw PosException.Forbidden();
        var sale = await Repository.FindDraftAsync(saleId, ct) ?? throw PosException.Missing();
        if (sale.OrganizationId != OrgId) throw PosException.Missing();
        var store = await StoreScopeAsync(sale.OrganizationId, sale.StoreId, true, ct);
        if (request.Role == UserRole.Manager && await SelectedStoreAsync(ct) != sale.StoreId) throw PosException.Forbidden();
        if (!sale.CompletedOn.HasValue || sale.DeletedOn.HasValue) throw PosException.Conflict("Only completed sales can be refunded or voided.");
        var refunds = await RefundsWithLinesAsync(saleId, ct);
        if (refunds.Any(x => x.Kind == VoidKind)) throw PosException.Conflict("This sale was voided.");
        if (refunds.Count != expectedRevision) throw PosException.Conflict("Refunds changed since you loaded this sale. Reload before refunding.");
        return new(sale, store, refunds, RefundedQuantities(refunds));
    }

    private async Task<RefundView> RecordRefundAsync(RefundContext context, string kind, List<(CheckoutDraftLine Line, int Quantity)> requested, string reason, string method, CancellationToken ct)
    {
        if (method is not (CashTender or ExternalCardTender)) throw PosException.Invalid("Refund method must be cash or card-external.");
        var sale = context.Sale;
        var gross = sale.Lines.Aggregate(0L, (sum, x) => checked(sum + checked(x.UnitPriceCents * x.Quantity)));
        var refundedAmount = context.Refunds.Sum(x => x.AmountCents);
        var refundedTax = context.Refunds.Sum(x => x.TaxCents);
        var completesSale = sale.Lines.All(line => context.RefundedQuantities.GetValueOrDefault(line.Id) + requested.Where(x => x.Line.Id == line.Id).Sum(x => x.Quantity) == line.Quantity);
        var part = requested.Aggregate(0L, (sum, x) => checked(sum + checked(x.Line.UnitPriceCents * x.Quantity)));
        // Discounts and tax are returned in proportion to the refunded share of the gross; the final refund takes the remainder so totals reconcile exactly.
        var amount = completesSale ? sale.TotalCents - refundedAmount : Proportion(sale.TotalCents, part, gross);
        var tax = completesSale ? sale.TaxAmountCents - refundedTax : Proportion(sale.TaxAmountCents, part, gross);
        if (amount <= 0) throw PosException.Conflict("Nothing remains to refund on these lines.");

        var counter = await Repository.FindAsync<StoreReceiptCounter>(x => x.StoreId == sale.StoreId, ct);
        if (counter == null) { counter = new StoreReceiptCounter { StoreId = sale.StoreId }; Repository.Add(counter); }
        counter.LastNumber++;
        var categories = (await Repository.ListAsync<Product, ProductCategory>(x => requested.Select(r => r.Line.ProductId).Contains(x.Id), x => new ProductCategory(x.Id, x.CategoryId), MaximumCartLines, ct))
            .ToDictionary(x => x.Id, x => x.CategoryId);
        var refund = new AlphaRefund { OrganizationId = sale.OrganizationId, StoreId = sale.StoreId, RegisterId = sale.RegisterId, SaleId = sale.Id, SaleCashierId = sale.CashierId,
            Kind = kind, Currency = sale.Currency, AmountCents = amount, TaxCents = Math.Clamp(tax, 0, amount), Method = method, ReceiptNumber = counter.LastNumber,
            Reason = reason, ActorId = ActorId };
        var allocated = 0L;
        for (var i = 0; i < requested.Count; i++)
        {
            var (line, quantity) = requested[i];
            var lineGross = checked(line.UnitPriceCents * quantity);
            var lineAmount = i == requested.Count - 1 ? amount - allocated : Proportion(amount, lineGross, part);
            allocated += lineAmount;
            refund.Lines.Add(new AlphaRefundLine { RefundId = refund.Id, SaleLineId = line.Id, ProductId = line.ProductId, CategoryId = categories.GetValueOrDefault(line.ProductId),
                Name = line.Name, Sku = line.Sku, Quantity = quantity, AmountCents = lineAmount });
        }
        Repository.Add(refund);
        Audit(kind == VoidKind ? "Alpha.Sale.Voided" : "Alpha.Sale.Refunded", refund.Id, sale.StoreId);
        return MapRefund(refund);
    }

    private sealed record ProductCategory(Guid Id, Guid CategoryId);

    private async Task<List<AlphaRefund>> RefundsWithLinesAsync(Guid saleId, CancellationToken ct)
    {
        var refunds = await Repository.ListAsync<AlphaRefund, AlphaRefund>(x => x.SaleId == saleId, x => x, MaximumCartLines * 10, ct);
        var ids = refunds.Select(x => x.Id).ToArray();
        var lines = ids.Length == 0 ? [] : await Repository.ListAsync<AlphaRefundLine, AlphaRefundLine>(x => ids.Contains(x.RefundId), x => x, MaximumCartLines * 100, ct);
        foreach (var refund in refunds) refund.Lines = lines.Where(x => x.RefundId == refund.Id).ToList();
        return refunds.OrderBy(x => x.CreatedOn).ThenBy(x => x.ReceiptNumber).ToList();
    }

    private static Dictionary<Guid, int> RefundedQuantities(IEnumerable<AlphaRefund> refunds) =>
        refunds.SelectMany(x => x.Lines).GroupBy(x => x.SaleLineId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

    private static SaleRefundsView BuildSaleRefunds(CheckoutDraft sale, List<AlphaRefund> refunds, Dictionary<Guid, int> refunded)
    {
        var voided = refunds.Any(x => x.Kind == VoidKind);
        var refundedCents = refunds.Sum(x => x.AmountCents);
        return new(sale.Id, sale.Currency, sale.TotalCents, refundedCents, voided ? 0 : sale.TotalCents - refundedCents, refunds.Count, voided,
            sale.Lines.OrderBy(x => x.Name).Select(x => new RefundableLineView(x.Id, x.ProductId, x.Name, x.Sku, x.Quantity, refunded.GetValueOrDefault(x.Id),
                voided ? 0 : x.Quantity - refunded.GetValueOrDefault(x.Id))).ToArray(),
            refunds.Select(MapRefund).ToArray());
    }

    private static long Proportion(long amount, long part, long whole) => whole <= 0 ? 0 : (long)(checked((decimal)amount * part) / whole);

    private static string RefundReason(string? value) =>
        (value ?? "").Trim() is { Length: >= 3 and <= 200 } reason ? reason : throw PosException.Invalid("Give a 3–200 character reason.");

    private static RefundLineView MapRefundLine(AlphaRefundLine x) => new(x.SaleLineId, x.ProductId, x.Name, x.Sku, x.Quantity, x.AmountCents);

    private static RefundView MapRefund(AlphaRefund x) => new(x.Id, x.SaleId, x.Kind, x.Currency, x.AmountCents, x.TaxCents, x.Method, x.ShiftId, x.ReceiptNumber,
        x.Reason, x.ActorId, x.CreatedOn, x.Lines.Select(MapRefundLine).ToArray());
}

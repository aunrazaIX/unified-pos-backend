using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Infrastructure.Databases;
using UnifiedPOS.Infrastructure.Storage;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository(POSContext context, LocalStoreImageStorage? fileStorage = null) : IAlphaRepository
{
    public async Task<DataListResponse<CategoryView>> CategoriesAsync(Guid organizationId, Pagination page, CancellationToken ct)
    {
        var search = page.SearchString?.ToUpperInvariant();
        var query = context.Set<Category>().AsNoTracking().Where(x => x.OrganizationId == organizationId &&
            (search == null || x.Name.ToUpper().Contains(search)));
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(x => x.Name.ToUpper()).ThenBy(x => x.Name).ThenBy(x => x.Id)
            .Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize)
            .Select(x => new CategoryView(x.Id, x.Name)).ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }

    public Task<List<StoreLocationImage>> StoreImagesAsync(Guid storeId, CancellationToken ct) => context.Set<StoreLocationImage>().Where(x => x.StoreId == storeId).OrderBy(x => x.DisplayOrder).ToListAsync(ct);
    public Task<T?> FindAsync<T>(Expression<Func<T, bool>> filter, CancellationToken ct) where T : Entity => context.Set<T>().SingleOrDefaultAsync(filter, ct);
    public Task<int> CountAsync<T>(Expression<Func<T, bool>> filter, CancellationToken ct) where T : Entity => context.Set<T>().AsNoTracking().CountAsync(filter, ct);
    public Task<bool> AnyAsync<T>(Expression<Func<T, bool>> filter, CancellationToken ct) where T : Entity => context.Set<T>().AnyAsync(filter, ct);
    public Task<DataListResponse<TResult>> PageAsync<T, TResult>(Expression<Func<T, bool>> filter, Expression<Func<T, TResult>> select, Pagination page, CancellationToken ct) where T : Entity => RepositoryQuery.PageAsync(context.Set<T>(), filter, select, page, ct);
    public void Add<T>(T entity) where T : Entity => context.Add(entity);
    public void Remove<T>(T entity) where T : Entity => context.Remove(entity);
    public Task<List<TResult>> ListAsync<T, TResult>(Expression<Func<T, bool>> filter, Expression<Func<T, TResult>> select, int take, CancellationToken ct) where T : Entity =>
        context.Set<T>().AsNoTracking().Where(filter).OrderByDescending(x => x.CreatedOn).ThenBy(x => x.Id).Take(take).Select(select).ToListAsync(ct);
    // Cash sales are net of cash refunds and voids paid out of the same drawer.
    public async Task<List<UnifiedPOS.Application.DTOs.OperationsDTO.ShiftSales>> ShiftSalesAsync(Guid[] shiftIds, CancellationToken ct)
    {
        var sales = await context.Set<CheckoutDraft>().AsNoTracking()
            .Where(x => x.ShiftId != null && shiftIds.Contains(x.ShiftId.Value) && x.CompletedOn != null)
            .GroupBy(x => x.ShiftId!.Value).Select(g => new { ShiftId = g.Key, Count = g.Count(), Cash = g.Sum(x => x.PlannedCashCents) }).ToListAsync(ct);
        var refunds = await context.Set<AlphaRefund>().AsNoTracking()
            .Where(x => x.ShiftId != null && shiftIds.Contains(x.ShiftId.Value) && x.Method == "cash")
            .GroupBy(x => x.ShiftId!.Value).Select(g => new { ShiftId = g.Key, Cash = g.Sum(x => x.AmountCents) }).ToDictionaryAsync(x => x.ShiftId, x => x.Cash, ct);
        var byShift = sales.ToDictionary(x => x.ShiftId);
        return shiftIds.Distinct().Where(id => byShift.ContainsKey(id) || refunds.ContainsKey(id))
            .Select(id => new UnifiedPOS.Application.DTOs.OperationsDTO.ShiftSales(id, byShift.TryGetValue(id, out var sale) ? sale.Count : 0,
                (sale?.Cash ?? 0) - refunds.GetValueOrDefault(id))).ToList();
    }
    public Task<List<UnifiedPOS.Application.DTOs.OperationsDTO.CurrencyTotals>> CompletedTotalsAsync(Expression<Func<CheckoutDraft, bool>> filter, CancellationToken ct) => context.Set<CheckoutDraft>().AsNoTracking()
        .Where(filter).Where(x => x.CompletedOn != null && x.DeletedOn == null).GroupBy(x => x.Currency).OrderBy(g => g.Key)
        .Select(g => new UnifiedPOS.Application.DTOs.OperationsDTO.CurrencyTotals(g.Key, g.Count(), g.Sum(x => x.TotalCents), g.Sum(x => x.TaxAmountCents), g.Sum(x => x.PlannedCashCents), g.Sum(x => x.PlannedCardCents)))
        .ToListAsync(ct);
    public async Task<DataListResponse<StoreDayClose>> DayClosesAsync(Guid storeId, Pagination page, CancellationToken ct)
    {
        var query = context.Set<StoreDayClose>().AsNoTracking().Where(x => x.StoreId == storeId);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.BusinessDate).ThenBy(x => x.Id).Skip((page.CurrentPage - 1) * page.PageSize).Take(page.PageSize)
            .Include(x => x.Totals).AsSplitQuery().ToListAsync(ct);
        return new(items, count, page.CurrentPage, page.PageSize);
    }
    public Task<CheckoutDraft?> FindDraftAsync(Guid id, CancellationToken ct) => context.Set<CheckoutDraft>().Include(x => x.Lines).Include(x => x.Tenders).Include(x => x.Discounts).AsSplitQuery().SingleOrDefaultAsync(x => x.Id == id, ct);
    public Task<DataListResponse<DraftView>> DraftsAsync(Expression<Func<CheckoutDraft, bool>> filter, Pagination page, CancellationToken ct) => RepositoryQuery.PageAsync(context.Set<CheckoutDraft>(), filter,
        x => new DraftView(x.Id, x.OrganizationId, x.StoreId, x.RegisterId, x.CashierId, x.CashierName, x.RegisterName, x.Currency, x.CompletedOn == null ? "draft" : "completed", x.PaymentStatus, x.Lines.Any(l => l.PriceSource == UnifiedPOS.Application.Services.AlphaService.OverridePriceSource) ? UnifiedPOS.Application.Services.AlphaService.OverrideCalculationBasis : UnifiedPOS.Application.Services.AlphaService.CatalogCalculationBasis, x.Revision, x.TotalCents, x.PlannedCashCents, x.PlannedCardCents, x.CreatedOn, x.ModifiedOn, x.CompletedOn,
            x.Lines.Select(l => new DraftLineView(l.ProductId, l.Name, l.Sku, l.Quantity, l.UnitPriceCents, l.PriceSource, l.ServerPriceCents, l.PriceOverrideReason)).ToArray(), x.SubtotalCents, x.TaxAmountCents, x.TaxEnabled, x.TaxRateBasisPoints, x.TaxMode, x.AppliedTaxConfigurationRevision,
            x.ChangeDueCents, x.Tenders.OrderBy(t => t.Sequence).Select(t => new TenderView(t.Method, t.AmountCents, t.CashReceivedCents, t.ChangeCents)).ToArray(), x.ShiftId, x.ReceiptNumber, x.CustomerId, x.CustomerName, x.DiscountCents,
            x.Discounts.OrderBy(d => d.Source).Select(d => new AppliedDiscountView(d.DiscountId, d.DiscountRevision, d.Name, d.Source, d.AmountCents, d.Reason)).ToArray()), page, ct);
    public Task<List<ActivityView>> ActivityAsync(Expression<Func<CheckoutDraft, bool>> filter, CancellationToken ct) => context.Set<CheckoutDraft>().AsNoTracking().Where(filter)
        .GroupBy(x => new { x.Currency, Completed = x.CompletedOn != null })
        .Select(g => new ActivityView(g.Key.Currency, g.Key.Completed, g.Count(), g.Sum(x => x.Lines.Sum(l => (long)l.Quantity)), g.Sum(x => x.TotalCents))).ToListAsync(ct);

    public Task<List<User>> RegisterCashiersAsync(Guid storeId, Guid registerId, Guid[] ids, CancellationToken ct) => context.Set<User>().Include(x => x.Locations).Include(x => x.Registers).AsSplitQuery()
        .Where(x => ids.Contains(x.Id) || (x.Locations.Any(l => l.LocationId == storeId) && x.Registers.Any(r => r.RegisterId == registerId))).OrderBy(x => x.Id).Take(1001).ToListAsync(ct);
    public Task<List<Session>> ActiveSessionsAsync(Guid[] userIds, CancellationToken ct) => context.Set<Session>().Where(x => userIds.Contains(x.UserId) && !x.Revoked).OrderBy(x => x.Id).Take(10001).ToListAsync(ct);

    // Foreign keys are the final race-safe guard; preflight checks provide useful conflict responses.
    public async Task<bool> HasDependenciesAsync(string kind, Guid id, CancellationToken ct) => kind switch
    {
        "organization" => await context.Set<Location>().AnyAsync(x => x.OrganizationId == id, ct) || await context.Set<User>().AnyAsync(x => x.OrganizationId == id, ct) || await context.Set<Category>().AnyAsync(x => x.OrganizationId == id, ct) || await context.Set<Product>().AnyAsync(x => x.OrganizationId == id, ct) || await context.Set<Customer>().AnyAsync(x => x.OrganizationId == id, ct),
        "store" => await context.Set<CashShift>().AnyAsync(x => x.StoreId == id, ct) || await context.Set<RevenueTarget>().AnyAsync(x => x.StoreId == id, ct) || await context.Set<DiscountApproval>().AnyAsync(x => x.StoreId == id, ct) || await context.Set<StoreDayClose>().AnyAsync(x => x.StoreId == id, ct) || await context.Set<StoreReceiptCounter>().AnyAsync(x => x.StoreId == id, ct) || await context.Set<DiscountReference>().AnyAsync(x => x.StoreId == id, ct) || await context.Set<StoreProductPrice>().AnyAsync(x => x.StoreId == id, ct) || await context.Set<StoreLocationImage>().AnyAsync(x => x.StoreId == id, ct) || await context.Set<Register>().AnyAsync(x => x.LocationId == id, ct) || await context.Set<UserLocation>().AnyAsync(x => x.LocationId == id, ct) || await context.Set<Product>().AnyAsync(x => x.SubmittedAtLocationId == id, ct) || await context.Set<CheckoutDraft>().AnyAsync(x => x.StoreId == id, ct) || await context.Set<StoreStock>().AnyAsync(x => x.LocationId == id, ct) || await context.Set<Sale>().AnyAsync(x => x.LocationId == id, ct) || await context.Set<DayClose>().AnyAsync(x => x.LocationId == id, ct),
        "register" => await context.Set<CashShift>().AnyAsync(x => x.RegisterId == id, ct) || await context.Set<DiscountApproval>().AnyAsync(x => x.RegisterId == id, ct) || await context.Set<UserRegister>().AnyAsync(x => x.RegisterId == id, ct) || await context.Set<Session>().AnyAsync(x => x.RegisterId == id, ct) || await context.Set<Shift>().AnyAsync(x => x.RegisterId == id, ct) || await context.Set<CheckoutDraft>().AnyAsync(x => x.RegisterId == id, ct) || await context.Set<Sale>().AnyAsync(x => x.RegisterId == id, ct),
        "user" => await context.Set<CashShift>().AnyAsync(x => x.OpenedBy == id, ct) || await context.Set<DiscountApproval>().AnyAsync(x => x.ApprovedBy == id, ct) || await context.Set<Shift>().AnyAsync(x => x.CashierId == id, ct) || await context.Set<CheckoutDraft>().AnyAsync(x => x.CashierId == id, ct) || await context.Set<Sale>().AnyAsync(x => x.CashierId == id, ct),
        "product" => await context.Set<DiscountReference>().AnyAsync(x => x.ProductId == id, ct) || await context.Set<StoreProductPrice>().AnyAsync(x => x.ProductId == id, ct) || await context.Set<CheckoutDraftLine>().AnyAsync(x => x.ProductId == id, ct) || await context.Set<CartLine>().AnyAsync(x => x.ProductId == id, ct) || await context.Set<SaleLine>().AnyAsync(x => x.ProductId == id, ct) || await context.Set<StoreStock>().AnyAsync(x => x.ProductId == id, ct) || await context.Set<Product>().AnyAsync(x => x.ParentProductId == id || x.MergedIntoId == id, ct),
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}

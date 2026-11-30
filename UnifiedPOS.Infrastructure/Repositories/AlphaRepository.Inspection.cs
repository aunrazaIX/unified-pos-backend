using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;

namespace UnifiedPOS.Infrastructure.Repositories;

public sealed partial class AlphaRepository
{
    public Task<DataListResponse<object>> InspectLegacyAsync(Guid organizationId, string kind, Guid? id, Pagination page, CancellationToken ct)
    {
        Task<DataListResponse<object>> Read<T>(Expression<Func<T, bool>> scope, Expression<Func<T, object>> projection) where T : Entity =>
            RepositoryQuery.PageAsync(context.Set<T>().Where(x => !id.HasValue || x.Id == id), scope, projection, page, ct);

        return kind switch
        {
            "categories" => Read<Category>(x => x.OrganizationId == organizationId, x => new { x.Id, x.OrganizationId, x.Name }),
            "stock" => Read<StoreStock>(x => context.Set<Location>().Any(l => l.Id == x.LocationId && l.OrganizationId == organizationId), x => new { x.Id, x.LocationId, x.ProductId, x.Quantity, x.IsBlocked }),
            "customers" => Read<Customer>(x => x.OrganizationId == organizationId, x => new { x.Id, x.OrganizationId, x.Name, x.Phone }),
            "shifts" => Read<Shift>(x => context.Set<Register>().Any(r => r.Id == x.RegisterId && context.Set<Location>().Any(l => l.Id == r.LocationId && l.OrganizationId == organizationId)), x => new { x.Id, x.RegisterId, x.CashierId, x.StartingCash, x.ClosedOn, x.ReviewedBy }),
            "carts" => Read<Cart>(x => context.Set<Shift>().Any(s => s.Id == x.ShiftId && context.Set<Register>().Any(r => r.Id == s.RegisterId && context.Set<Location>().Any(l => l.Id == r.LocationId && l.OrganizationId == organizationId))), x => new { x.Id, x.ShiftId, x.CustomerId, x.Status, x.DiscountAmount, Lines = x.Lines.Select(l => new { l.Id, l.ProductId, l.Quantity }).ToArray() }),
            "sales" => Read<Sale>(x => x.OrganizationId == organizationId, x => new { x.Id, x.OrganizationId, x.LocationId, x.RegisterId, x.CashierId, x.ShiftId, x.CartId, x.CustomerId, x.Currency, x.Status, x.Subtotal, x.Discount, x.Tax, x.Total, x.ReceiptNumber, x.CompletedOn, Lines = x.Lines.Select(l => new { l.Id, l.ProductId, l.CategoryId, l.Name, l.Sku, l.Quantity, l.UnitPrice, l.Tax, l.Total }).ToArray(), Payments = x.Payments.Select(p => new { p.Id, p.Tender, p.Amount, p.Received, p.Change }).ToArray() }),
            "refunds" => Read<Refund>(x => context.Set<Sale>().Any(s => s.Id == x.SaleId && s.OrganizationId == organizationId), x => new { x.Id, x.SaleId, x.ShiftId, x.Amount, x.ApprovedBy, x.Reason, Lines = x.Lines.Select(l => new { l.Id, l.SaleLineId, l.Quantity, l.Amount }).ToArray() }),
            "day-closes" => Read<DayClose>(x => context.Set<Location>().Any(l => l.Id == x.LocationId && l.OrganizationId == organizationId), x => new { x.Id, x.LocationId, x.BusinessDate, x.ClosedBy, x.SalesTotal, x.RefundTotal }),
            "audits" => Read<AuditEvent>(x => x.OrganizationId == organizationId, x => new { x.Id, x.OrganizationId, x.LocationId, x.ActorId, x.EntityId, x.Action, x.Reason, x.CreatedOn }),
            "operations" => Read<Operation>(x => x.OrganizationId == organizationId, x => new { x.Id, x.OrganizationId, x.ActorId, x.Key, x.CreatedOn }),
            "outbox" => Read<OutboxMessage>(x => x.OrganizationId == organizationId, x => new { x.Id, x.OrganizationId, x.AggregateId, x.Type, x.CreatedOn }),
            _ => throw PosException.Invalid("Unknown inspection kind.")
        };
    }
}

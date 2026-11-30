using System.Data;
using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Infrastructure.Databases;

namespace UnifiedPOS.Infrastructure.Bootstrap;

public sealed class CatalogNameNormalizer(POSContext context)
{
    // Run explicitly during rollout, with catalog writers stopped. Any duplicate rolls back all batches.
    public async Task NormalizeAsync(CancellationToken ct = default)
    {
        await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            while (true)
            {
                var products = await context.Set<Product>().Where(x => x.NormalizedName == null).OrderBy(x => x.Id).Take(500).ToListAsync(ct);
                if (products.Count == 0) break;
                foreach (var product in products)
                {
                    product.NormalizedName = AlphaService.NormalizeName(product.Name);
                    if (product.NormalizedName.Length is < 1 or > 800) throw new InvalidOperationException("Catalog contains a name that requires manual review before normalization.");
                }
                await context.SaveChangesAsync(ct);
                context.ChangeTracker.Clear();
            }
            await transaction.CommitAsync(ct);
        });
    }
}

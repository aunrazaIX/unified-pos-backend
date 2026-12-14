using System.Linq.Expressions;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    private const int MaximumDuplicateMatches = 50;

    // The same predicates product creation enforces, so a client can resolve conflicts before submitting.
    private static Expression<Func<Product, bool>> ExactProductMatch(Guid organizationId, string normalized, string sku, string? barcode) => x =>
        x.OrganizationId == organizationId && ((sku != "" && (x.Sku == sku || x.Barcode == sku)) || (barcode != null && (x.Barcode == barcode || x.Sku == barcode)) || (normalized != "" && x.NormalizedName == normalized));

    private static Expression<Func<Product, bool>> SimilarProductMatch(Guid organizationId, string name, string normalized, Guid[] confirmed) => x =>
        x.OrganizationId == organizationId && x.MergedIntoId == null && !confirmed.Contains(x.Id) &&
        (x.Name.Contains(name) || name.Contains(x.Name) || (x.NormalizedName != null && (x.NormalizedName.Contains(normalized) || normalized.Contains(x.NormalizedName))));

    public async Task<ResponseMessage> ProductDuplicatesAsync(Guid organizationId, DuplicateQuery query, CancellationToken ct)
    {
        await CustomerReadScopeAsync(organizationId, ct);
        var name = query.Name?.Trim() ?? "";
        var normalized = NormalizeName(name);
        var sku = query.Sku?.Trim().ToUpperInvariant() ?? "";
        var barcode = string.IsNullOrWhiteSpace(query.Barcode) ? null : query.Barcode.Trim().ToUpperInvariant();
        if (normalized.Length == 0 && sku.Length == 0 && barcode == null) throw PosException.Invalid("Give a name, sku or barcode to check.");
        var page = new Pagination { PageSize = MaximumDuplicateMatches };
        var exact = await Repository.PageAsync(ExactProductMatch(organizationId, normalized, sku, barcode), x => new DuplicateMatchView(x.Id, x.Name, x.Sku, x.Barcode, x.MergedIntoId), page, ct);
        var similar = normalized.Length == 0 ? new DataListResponse<DuplicateMatchView>([], 0, 1, MaximumDuplicateMatches)
            : await Repository.PageAsync(SimilarProductMatch(organizationId, name, normalized, exact.Items.Select(x => x.Id).ToArray()), x => new DuplicateMatchView(x.Id, x.Name, x.Sku, x.Barcode, x.MergedIntoId), page, ct);
        return ResponseMessage.Ok(new DuplicateCheckView(exact.Items.ToArray(), similar.Items.ToArray(), exact.TotalCount > 0));
    }
}

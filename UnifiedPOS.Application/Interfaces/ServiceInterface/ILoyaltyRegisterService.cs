using UnifiedPOS.Application.LoyaltyProgram;

namespace UnifiedPOS.Application.Interfaces.ServiceInterface
{
    /// <summary>The register side of the loyalty program: identify the member, quote, commit and void a sale.</summary>
    public interface ILoyaltyRegisterService
    {
        Task<MemberLookup> LookupAsync(string? memberCode, string? phone, CancellationToken ct);
        Task<SaleQuote> QuoteAsync(SaleInput input, CancellationToken ct);
        Task<SaleResult> CommitAsync(CommitSaleInput input, CancellationToken ct);
        Task<VoidResult> VoidAsync(Guid transactionId, CancellationToken ct);

        /// <summary>A store's sales on one local date (today if omitted), newest first; the caller's own store when none is given.</summary>
        Task<IReadOnlyList<SaleSummary>> ListForStoreAsync(Guid? storeId, DateOnly? localDate, CancellationToken ct);
    }
}

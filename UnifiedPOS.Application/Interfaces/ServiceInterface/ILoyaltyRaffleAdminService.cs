using UnifiedPOS.Application.LoyaltyProgram;

namespace UnifiedPOS.Application.Interfaces.ServiceInterface
{
    /// <summary>Staff view of raffle periods, their participants and the draw (BR-F01 to BR-F07).</summary>
    public interface ILoyaltyRaffleAdminService
    {
        Task<IReadOnlyList<RaffleSummary>> ListAsync(CancellationToken ct);
        Task<IReadOnlyList<RaffleEntrySummary>> EntriesAsync(Guid raffleId, CancellationToken ct);
        Task<RaffleSummary> DrawAsync(Guid raffleId, CancellationToken ct);
    }
}

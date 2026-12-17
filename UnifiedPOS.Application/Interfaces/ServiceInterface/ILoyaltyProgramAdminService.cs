using UnifiedPOS.Application.LoyaltyProgram;

namespace UnifiedPOS.Application.Interfaces.ServiceInterface
{
    /// <summary>Program-level administration: settings, store profiles, ledger check and the summary report.</summary>
    public interface ILoyaltyProgramAdminService
    {
        Task<IReadOnlyList<SettingValue>> ListSettingsAsync(CancellationToken ct);
        Task<IReadOnlyList<SettingValue>> UpdateSettingsAsync(IReadOnlyDictionary<string, string> changes, CancellationToken ct);
        Task<IReadOnlyList<StoreView>> ListStoresAsync(CancellationToken ct);
        Task<StoreView> GetStoreAsync(Guid storeId, CancellationToken ct);
        Task<StoreView> UpdateStoreProfileAsync(Guid storeId, StoreProfileInput input, CancellationToken ct);
        Task<IReadOnlyList<InvariantViolation>> CheckLedgerAsync(CancellationToken ct);
        /// <summary>Runs <c>expire_points</c>, <c>send_expiry_reminders</c> or <c>close_raffle_periods</c> for the caller's organization now.</summary>
        Task<JobRunResult> RunJobAsync(string name, CancellationToken ct);
        Task<ReportSummary> SummaryAsync(DateOnly? from, DateOnly? to, Guid? storeId, CancellationToken ct);
    }
}

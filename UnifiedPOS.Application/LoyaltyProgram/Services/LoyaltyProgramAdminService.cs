using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>
/// Settings, store profiles, the ledger check and the summary report of one organization's program. Settings change
/// future activity only. Stores themselves (name, address, active) are maintained as POS locations.
/// </summary>
public sealed class LoyaltyProgramAdminService(
    IUnitOfWork uow,
    IRequestContext request,
    LoyaltyLedgerService ledger,
    LoyaltySettingsService settingsService,
    LoyaltyJobRunner jobs,
    TimeProvider clock,
    ILogger<LoyaltyProgramAdminService> logger) : LoyaltyServiceBase(uow, request), ILoyaltyProgramAdminService
{
    public const int MaxReportDays = 366;
    public const int DefaultReportDays = 30;
    public const int MaxStoreCodeLength = 16;
    public const int MaxGeofenceRadiusM = 10_000;

    /// <summary>Every setting with its value, default and decision status (for the admin settings screen).</summary>
    public async Task<IReadOnlyList<SettingValue>> ListSettingsAsync(CancellationToken ct)
    {
        EnsureAdminRead();
        var rows = await uow.LoyaltyAdminRepository.ListSettingsAsync(OrgId, ct);
        var values = ProgramSettingsSnapshot.FromJsonValues(rows.ToDictionary(r => r.Key, r => r.Value.Value)).ToJsonValues();
        var defaults = ProgramSettingsSnapshot.Defaults.ToJsonValues();
        return SettingKeys.All
            .Select(d => new SettingValue(d, values[d.Key], defaults[d.Key], rows.GetValueOrDefault(d.Key)?.UpdatedAt))
            .ToList();
    }

    /// <summary>
    /// Validates the whole resulting snapshot, saves the keys whose value changed, and writes one audit row per key.
    /// Throws <c>SETTING_INVALID</c> without saving anything if a value is invalid.
    /// </summary>
    public async Task<IReadOnlyList<SettingValue>> UpdateSettingsAsync(IReadOnlyDictionary<string, string> changes, CancellationToken ct)
    {
        EnsureAdmin();
        var unknown = changes.Keys.FirstOrDefault(key => SettingKeys.All.All(d => d.Key != key));
        if (unknown is not null)
        {
            throw new DomainError(ErrorCodes.SettingInvalid, $"{unknown} is not a setting.");
        }

        await uow.ExecuteAsync(async () =>
        {
            var current = await settingsService.GetAsync(OrgId, ct);
            var updated = ProgramSettingsSnapshot.FromJsonValues(changes, current).EnsureValid();
            var before = current.ToJsonValues();
            var after = updated.ToJsonValues();
            var stored = await uow.LoyaltyAdminRepository.ListSettingsAsync(OrgId, ct);
            var now = clock.GetUtcNow();

            foreach (var key in changes.Keys)
            {
                if (stored.ContainsKey(key) && before[key] == after[key])
                {
                    continue;
                }
                if (!stored.TryGetValue(key, out var row))
                {
                    row = new ProgramSetting { OrganizationId = OrgId, Key = key, Value = after[key] };
                    uow.LoyaltyAdminRepository.AddSetting(row);
                }
                row.Value = after[key];
                row.UpdatedBy = ActorId;
                row.UpdatedAt = now;

                Audit("loyalty.settings.update", OrgId, reason: $"{key}: {before[key]} -> {after[key]}");
                logger.LogInformation("Setting {Key} of organization {OrganizationId} changed from {Before} to {After} by user {UserId}",
                    key, OrgId, before[key], after[key], ActorId);
            }
            return true;
        }, ct);
        return await ListSettingsAsync(ct);
    }

    public async Task<IReadOnlyList<StoreView>> ListStoresAsync(CancellationToken ct)
    {
        EnsureAdminRead();
        var settings = await settingsService.GetAsync(OrgId, ct);
        return (await uow.LoyaltyAdminRepository.ListStoresAsync(OrgId, ct)).Select(s => ToView(s, settings)).ToList();
    }

    public async Task<StoreView> GetStoreAsync(Guid storeId, CancellationToken ct)
    {
        EnsureAdminRead();
        var store = await uow.LoyaltyAdminRepository.FindStoreAsync(OrgId, storeId, ct)
            ?? throw new DomainError(ErrorCodes.NotFound, "Store not found.");
        return ToView(store, await settingsService.GetAsync(OrgId, ct));
    }

    /// <summary>Sets the loyalty profile of a POS store: its code, geofence radius and pilot flag.</summary>
    public async Task<StoreView> UpdateStoreProfileAsync(Guid storeId, StoreProfileInput input, CancellationToken ct)
    {
        EnsureAdmin();
        var code = input.Code.Trim().ToUpperInvariant();
        await uow.ExecuteAsync(async () =>
        {
            if (await uow.LoyaltyAdminRepository.FindStoreAsync(OrgId, storeId, ct) is null)
            {
                throw new DomainError(ErrorCodes.NotFound, "Store not found.");
            }
            if (await uow.LoyaltyAdminRepository.StoreCodeTakenAsync(OrgId, code, storeId, ct))
            {
                throw new DomainError(ErrorCodes.ValidationError, $"Store code {code} is already used.");
            }

            var profile = await uow.LoyaltyAdminRepository.FindStoreProfileAsync(OrgId, storeId, ct);
            if (profile is null)
            {
                profile = new LoyaltyStoreProfile { LocationId = storeId, OrganizationId = OrgId, Code = code };
                uow.LoyaltyAdminRepository.AddStoreProfile(profile);
            }
            profile.Code = code;
            profile.GeofenceRadiusM = input.GeofenceRadiusM;
            profile.IsPilot = input.IsPilot;

            Audit("loyalty.store.update", storeId, storeId, $"code {code}, radius {input.GeofenceRadiusM?.ToString() ?? "default"}, pilot {input.IsPilot}");
            return true;
        }, ct);
        logger.LogInformation("Store {StoreId} loyalty profile ({Code}) updated by user {UserId}: pilot {IsPilot}", storeId, code, ActorId, input.IsPilot);
        return await GetStoreAsync(storeId, ct);
    }

    /// <summary>The broken ledger invariants of the organization's customers; empty when all hold.</summary>
    public async Task<IReadOnlyList<InvariantViolation>> CheckLedgerAsync(CancellationToken ct)
    {
        EnsureAdminRead();
        var violations = await ledger.CheckInvariantsAsync(OrgId, null, ct);
        if (violations.Count > 0)
        {
            logger.LogError("Ledger check of organization {OrganizationId} found {Count} broken invariants", OrgId, violations.Count);
        }
        return violations;
    }

    public async Task<JobRunResult> RunJobAsync(string name, CancellationToken ct)
    {
        EnsureAdmin();
        logger.LogInformation("Job {Job} started by user {UserId} for organization {OrganizationId}", name, ActorId, OrgId);
        return await jobs.RunAsync(OrgId, name, ct);
    }

    /// <param name="from">First local date; defaults to 30 days up to <paramref name="to"/>.</param>
    /// <param name="to">Last local date (inclusive); defaults to today.</param>
    public async Task<ReportSummary> SummaryAsync(DateOnly? from, DateOnly? to, Guid? storeId, CancellationToken ct)
    {
        EnsureStaffRead();
        var store = await ScopedStoreIdAsync(storeId, ct);
        var settings = await settingsService.GetAsync(OrgId, ct);
        var last = to ?? ExpiryCalculator.LocalDate(clock.GetUtcNow(), settings.TimeZone);
        var first = from ?? last.AddDays(1 - DefaultReportDays);
        if (last < first || last.DayNumber - first.DayNumber >= MaxReportDays)
        {
            throw new DomainError(ErrorCodes.ValidationError, $"Choose a range of 1 to {MaxReportDays} days, with 'from' before 'to'.");
        }

        var start = ExpiryCalculator.StartOfLocalDay(first, settings.TimeZone);
        var end = ExpiryCalculator.StartOfLocalDay(last.AddDays(1), settings.TimeZone);
        var figures = await uow.LoyaltyAdminRepository.GetReportFiguresAsync(OrgId, start, end, store, ct);
        return new ReportSummary(first, last, store, figures, figures.OutstandingPoints * 100 / settings.RedeemPointsPerDollar);
    }

    private static StoreView ToView(StoreRow store, ProgramSettingsSnapshot settings) =>
        new(store, store.GeofenceRadiusM ?? settings.GeofenceDefaultRadiusM);
}

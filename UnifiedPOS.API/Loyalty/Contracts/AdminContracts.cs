using System.Text.Json;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Application.LoyaltyProgram.Services;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Rules;
using UnifiedPOS.Domain.Loyalty.Settings;

namespace UnifiedPOS.API.Loyalty.Contracts;

/// <param name="Value">The value in effect (JSON).</param>
/// <param name="UpdatedAt">When it was last changed; null while the default applies.</param>
public sealed record SettingResponse(
    string Key, JsonElement Value, JsonElement DefaultValue, SettingStatus Status, string Description, DateTimeOffset? UpdatedAt);

public sealed record SettingsResponse(IReadOnlyList<SettingResponse> Settings);

/// <param name="Values">Setting key to its new JSON value, e.g. <c>{"earn.points_per_dollar": 2}</c>.</param>
public sealed record UpdateSettingsRequest(IReadOnlyDictionary<string, JsonElement> Values) : ILoyaltyRequest
{
    public IReadOnlyDictionary<string, string[]> Validate() =>
        Values is null or { Count: 0 }
            ? new Dictionary<string, string[]> { ["values"] = ["Send at least one setting."] }
            : new Dictionary<string, string[]>();
}

/// <summary>A POS store with its loyalty profile. Name, address and coordinates come from the POS location.</summary>
/// <param name="Code">Null until the store is set up for loyalty.</param>
/// <param name="GeofenceRadiusM">The radius in effect: the store's own, or <c>geofence.default_radius_m</c>.</param>
/// <param name="CustomGeofenceRadiusM">The store's own radius, if set.</param>
public sealed record StoreResponse(
    Guid Id,
    string? Code,
    string Name,
    string Address,
    string Region,
    decimal? Lat,
    decimal? Lng,
    int GeofenceRadiusM,
    int? CustomGeofenceRadiusM,
    bool IsPilot,
    bool Active);

/// <summary>The loyalty attributes of a store; everything else is edited on the POS location.</summary>
public sealed record UpdateStoreRequest(string Code, int? GeofenceRadiusM = null, bool IsPilot = false) : ILoyaltyRequest
{
    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(Code) || Code.Trim().Length > LoyaltyProgramAdminService.MaxStoreCodeLength
            || !Code.Trim().All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-'))
        {
            errors["code"] = [$"Use letters, digits and dashes, at most {LoyaltyProgramAdminService.MaxStoreCodeLength} characters."];
        }
        if (GeofenceRadiusM is <= 0 or > LoyaltyProgramAdminService.MaxGeofenceRadiusM)
        {
            errors["geofence_radius_m"] = [$"Must be between 1 and {LoyaltyProgramAdminService.MaxGeofenceRadiusM:N0}."];
        }
        return errors;
    }
}

/// <param name="Phone">Masked: <c>***-***-1234</c> (CLAUDE.md rule 9).</param>
/// <param name="Email">Masked: <c>j***@example.com</c>.</param>
public sealed record AdminCustomerResponse(
    Guid Id,
    string MemberCode,
    string? FirstName,
    string? LastName,
    string Phone,
    string Email,
    CustomerStatus Status,
    int Balance,
    DateTimeOffset CreatedAt);

public sealed record AdminCustomerPageResponse(IReadOnlyList<AdminCustomerResponse> Items, int Page, int PageSize, bool HasMore);

/// <summary>Points earned or credited together, with their expiry. Staff view only; customers never see "lots".</summary>
public sealed record LotResponse(
    Guid Id,
    PointLotSource Source,
    Guid? SourceRef,
    int PointsEarned,
    int PointsRemaining,
    DateTimeOffset EarnedAt,
    DateTimeOffset ExpiresAt,
    PointLotStatus Status,
    DateTimeOffset? RemindedAt);

public sealed record LedgerEntryResponse(
    Guid Id,
    LedgerEntryType EntryType,
    int Points,
    Guid? LotId,
    Guid? TransactionId,
    Guid? RaffleId,
    Guid? RefundExceptionId,
    string? Reason,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt);

/// <param name="Ledger">The latest entries, newest first.</param>
/// <param name="Wallet">What the customer sees: spendable points.</param>
/// <param name="LedgerBalance">The sum of the ledger; more than the wallet while points past expiry wait for the expiry job.</param>
public sealed record AdminCustomerDetailResponse(
    CustomerProfileResponse Customer,
    WalletResponse Wallet,
    int LedgerBalance,
    IReadOnlyList<LotResponse> Lots,
    IReadOnlyList<LedgerEntryResponse> Ledger);

/// <param name="Points">Positive to add, negative to remove (BR-A01).</param>
public sealed record AdjustmentRequest(int Points, string Reason) : ILoyaltyRequest
{
    public const int MaxPoints = 1_000_000;

    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (Points == 0 || Math.Abs((long)Points) > MaxPoints)
        {
            errors["points"] = [$"Must not be 0, and at most {MaxPoints:N0} either way."];
        }
        if (string.IsNullOrWhiteSpace(Reason) || Reason.Length > LoyaltyCustomerAdminService.MaxReasonLength)
        {
            errors["reason"] = [$"Required, at most {LoyaltyCustomerAdminService.MaxReasonLength} characters."];
        }
        return errors;
    }
}

public sealed record AdjustmentResponse(int Points, int BalanceBefore, int BalanceAfter);

public sealed record LogRefundRequest(Guid TransactionId, long RefundCents, string Note) : ILoyaltyRequest
{
    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (TransactionId == Guid.Empty)
        {
            errors["transaction_id"] = ["transaction_id is required."];
        }
        if (RefundCents <= 0)
        {
            errors["refund_cents"] = ["Must be above 0."];
        }
        if (string.IsNullOrWhiteSpace(Note) || Note.Length > LoyaltyRefundService.MaxNoteLength)
        {
            errors["note"] = [$"Required, at most {LoyaltyRefundService.MaxNoteLength} characters."];
        }
        return errors;
    }
}

/// <summary>Overrides of the suggested point changes (BR-V03); leave out to use the suggestion.</summary>
public sealed record ApproveRefundRequest(int? ReversePoints = null, int? RestorePoints = null) : ILoyaltyRequest
{
    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (ReversePoints < 0)
        {
            errors["reverse_points"] = ["Must not be negative."];
        }
        if (RestorePoints < 0)
        {
            errors["restore_points"] = ["Must not be negative."];
        }
        return errors;
    }
}

public sealed record RefundExceptionResponse(
    Guid Id,
    Guid TransactionId,
    Guid StoreId,
    string PosRef,
    Guid CustomerId,
    long RefundCents,
    string Note,
    RefundExceptionStatus Status,
    int SuggestedReversePoints,
    int SuggestedRestorePoints,
    int? FinalReversePoints,
    int? FinalRestorePoints,
    int ShortfallPoints,
    Guid LoggedBy,
    DateTimeOffset LoggedAt,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt);

/// <param name="Ok">True when every ledger invariant holds.</param>
/// <param name="Violations">Ids only, no personal data.</param>
public sealed record LedgerCheckResponse(bool Ok, IReadOnlyList<LedgerViolationResponse> Violations);

/// <param name="LotId">Null for a customer-level problem (balance vs. active lots).</param>
public sealed record LedgerViolationResponse(Guid CustomerId, Guid? LotId, string Problem);

/// <summary>Figures for a range of local dates. See <see cref="ReportSummary"/> for what a store filter covers.</summary>
/// <param name="MemberSales">Completed sales with a member identified (the share of sales with member ID).</param>
public sealed record ReportSummaryResponse(
    DateOnly From,
    DateOnly To,
    Guid? StoreId,
    int Members,
    int NewMembers,
    int ActiveMembers,
    int Sales,
    int MemberSales,
    long NetPaidCents,
    long PointsIssued,
    long PointsRedeemed,
    long PointsExpired,
    long OutstandingPoints,
    long OutstandingLiabilityCents,
    int PromoPushes);

internal static class AdminMappings
{
    public static SettingResponse ToResponse(this SettingValue s) => new(
        s.Definition.Key, Json(s.Value), Json(s.DefaultValue), s.Definition.Status, s.Definition.Description, s.UpdatedAt);

    public static StoreResponse ToResponse(this StoreView v) => new(
        v.Store.Id, v.Store.Code, v.Store.Name, v.Store.Address, v.Store.Region, v.Store.Latitude, v.Store.Longitude,
        v.GeofenceRadiusM, v.Store.GeofenceRadiusM, v.Store.IsPilot, v.Store.Active);

    public static AdminCustomerResponse ToResponse(this AdminCustomerRow r) => new(
        r.Member.CustomerId, r.Member.MemberCode, r.Member.FirstName, r.Member.LastName,
        Pii.MaskPhone(r.Member.PhoneE164), Pii.MaskEmail(r.Member.Email), r.Member.Status, r.Balance, r.Member.CreatedAt);

    public static AdminCustomerDetailResponse ToResponse(this AdminCustomerDetail d) => new(
        d.Member.ToResponse(),
        d.Wallet.ToResponse(),
        d.LedgerBalance,
        d.Lots.Select(l => new LotResponse(l.Id, l.Source, l.SourceRef, l.PointsEarned, l.PointsRemaining, l.EarnedAt,
            l.ExpiresAt, l.Status, l.RemindedAt)).ToList(),
        d.RecentEntries.Select(e => new LedgerEntryResponse(e.Id, e.EntryType, e.Points, e.LotId, e.TransactionId, e.RaffleId,
            e.RefundExceptionId, e.Reason, e.CreatedBy, e.CreatedAt)).ToList());

    public static RefundExceptionResponse ToResponse(this RefundExceptionSummary s)
    {
        var r = s.Exception;
        return new(r.Id, r.TransactionId, s.StoreId, s.PosRef, s.CustomerId, r.RefundCents, r.Note, r.Status,
            r.SuggestedReversePoints, r.SuggestedRestorePoints, r.FinalReversePoints, r.FinalRestorePoints, r.ShortfallPoints,
            r.LoggedBy, r.LoggedAt, r.DecidedBy, r.DecidedAt);
    }

    public static ReportSummaryResponse ToResponse(this ReportSummary r) => new(
        r.From, r.To, r.StoreId, r.Figures.Members, r.Figures.NewMembers, r.Figures.ActiveMembers, r.Figures.Sales,
        r.Figures.MemberSales, r.Figures.NetPaidCents, r.Figures.PointsIssued, r.Figures.PointsRedeemed, r.Figures.PointsExpired,
        r.Figures.OutstandingPoints, r.OutstandingLiabilityCents, r.Figures.PromoPushes);

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();
}

public sealed record RaffleWinnerResponse(
    Guid CustomerId,
    string MemberCode,
    string DisplayName,
    int Entries,
    long PrizeCents,
    PrizePayout Payout,
    Guid? LotId,
    string? VoucherCode);

/// <param name="PointsPerEntry">Expired points per entry, fixed when the period opened (BR-F03).</param>
/// <param name="Entries">Total entries at the period's points per entry.</param>
/// <param name="Seed">Hex seed of the draw, to reproduce it (BR-F05).</param>
public sealed record RaffleResponse(
    Guid Id,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    RaffleFrequency Frequency,
    RaffleStatus Status,
    long PrizeCents,
    int WinnersCount,
    int PointsPerEntry,
    int Participants,
    int ExpiredPoints,
    int Entries,
    string? Seed,
    DateTimeOffset? DrawnAt,
    Guid? DrawnBy,
    IReadOnlyList<RaffleWinnerResponse> Winners);

/// <summary>One member's part of a raffle period. Names are shown to staff only; phone and email are left out.</summary>
/// <param name="ExpiredPoints">Expired points credited to the period (BR-F02).</param>
/// <param name="Entries">At the period's points per entry (BR-F03).</param>
/// <param name="InDraw">False without an entry (BR-F03) or for a suspended member (BR-F04): no chance in the draw.</param>
public sealed record RaffleEntryResponse(
    Guid CustomerId, string MemberCode, string? FirstName, string? LastName, int ExpiredPoints, int Entries, bool InDraw);

public sealed record ExpiryJobResponse(int Customers, int Lots, int Points);

public sealed record ReminderJobResponse(int Customers, int Lots);

public sealed record RaffleJobResponse(int Closed, Guid CurrentRaffleId, DateOnly CurrentPeriodStart, DateOnly CurrentPeriodEnd);

/// <summary>What the job did; only the part for the job that ran is set.</summary>
public sealed record JobRunResponse(
    string Name, DateTimeOffset RanAt, ExpiryJobResponse? Expiry, ReminderJobResponse? Reminders, RaffleJobResponse? Raffles);

/// <param name="StoreIds">Pilot stores only (BR-M04).</param>
public sealed record PromotionRequest(
    string Title,
    string Description,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    IReadOnlyList<Guid> StoreIds,
    string? ImageUrl = null,
    string? ModisoftPromoRef = null,
    int Priority = 0,
    bool Active = true) : ILoyaltyRequest
{
    public const int MaxTitleLength = 120;
    public const int MaxDescriptionLength = 1000;
    public const int MaxImageUrlLength = 500;
    public const int MaxPromoRefLength = 64;

    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(Title) || Title.Length > MaxTitleLength)
        {
            errors["title"] = [$"Required, at most {MaxTitleLength} characters."];
        }
        if (string.IsNullOrWhiteSpace(Description) || Description.Length > MaxDescriptionLength)
        {
            errors["description"] = [$"Required, at most {MaxDescriptionLength} characters."];
        }
        if (ImageUrl is { } url && (url.Length > MaxImageUrlLength || !Uri.TryCreate(url, UriKind.Absolute, out var parsed) || parsed.Scheme is not ("http" or "https")))
        {
            errors["image_url"] = ["Use a full http or https URL."];
        }
        if (ModisoftPromoRef is { Length: > MaxPromoRefLength })
        {
            errors["modisoft_promo_ref"] = [$"At most {MaxPromoRefLength} characters."];
        }
        if (EndsAt <= StartsAt)
        {
            errors["ends_at"] = ["The end must be after the start."];
        }
        if (StoreIds is null or { Count: 0 })
        {
            errors["store_ids"] = ["Choose at least one store."];
        }
        return errors;
    }

    public PromotionInput ToInput() => new(Title, Description, ImageUrl, ModisoftPromoRef, StartsAt, EndsAt, Priority, Active, StoreIds);
}

public sealed record PromotionResponse(
    Guid Id,
    string Title,
    string Description,
    string? ImageUrl,
    string? ModisoftPromoRef,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int Priority,
    bool Active,
    IReadOnlyList<Guid> StoreIds);

public sealed record GeofenceEventRequest(Guid StoreId, string Event) : ILoyaltyRequest
{
    public const string Enter = "enter";

    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (StoreId == Guid.Empty)
        {
            errors["store_id"] = ["store_id is required."];
        }
        if (Event != Enter)
        {
            errors["event"] = [$"Only '{Enter}' is supported."];
        }
        return errors;
    }
}

/// <param name="PromotionId">The promotion pushed or, when nothing was pushed, the one to show in Offers.</param>
public sealed record GeofenceEventResponse(bool Pushed, PromoPushOutcome Outcome, Guid? PromotionId, Guid? NotificationId);

internal static class OperationsMappings
{
    public static RaffleResponse ToResponse(this RaffleSummary s)
    {
        var r = s.Raffle;
        return new(r.Id, r.PeriodStart, r.PeriodEnd, r.Frequency, r.Status, r.PrizeCents, r.WinnersCount, r.PointsPerEntry,
            s.Participants, s.ExpiredPoints, s.Entries, r.Seed, r.DrawnAt, r.DrawnBy,
            s.Winners.Select(w => new RaffleWinnerResponse(w.Winner.CustomerId, w.MemberCode, w.DisplayName, w.Winner.Entries,
                w.Winner.PrizeCents, w.Winner.Payout, w.Winner.LotId, w.Winner.VoucherCode)).ToList());
    }

    public static RaffleEntryResponse ToResponse(this RaffleEntrySummary e) => new(
        e.Member.CustomerId, e.Member.MemberCode, e.Member.FirstName, e.Member.LastName, e.ExpiredPoints, e.Entries, e.InDraw);

    public static JobRunResponse ToResponse(this JobRunResult r) => new(
        r.Name, r.RanAt,
        r.Expiry is null ? null : new ExpiryJobResponse(r.Expiry.Customers, r.Expiry.Lots, r.Expiry.Points),
        r.Reminders is null ? null : new ReminderJobResponse(r.Reminders.Customers, r.Reminders.Lots),
        r.Raffles is null ? null : new RaffleJobResponse(r.Raffles.Closed, r.Raffles.Current.Id, r.Raffles.Current.PeriodStart, r.Raffles.Current.PeriodEnd));

    public static PromotionResponse ToResponse(this Promotion p) => new(
        p.Id, p.Title, p.Description, p.ImageUrl, p.ModisoftPromoRef, p.StartsAt, p.EndsAt, p.Priority, p.Active,
        p.Stores.Select(s => s.StoreId).Order().ToList());

    public static GeofenceEventResponse ToResponse(this GeofenceResult r) =>
        new(r.Decision.Push, r.Decision.Outcome, r.Decision.PromotionId, r.Notification?.Id);
}

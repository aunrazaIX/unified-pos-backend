using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Application.LoyaltyProgram.Services;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Rules;

namespace UnifiedPOS.API.Loyalty.Contracts;

/// <summary>Field checks shared by the request records, phrased as the customer app shows them.</summary>
internal static class Check
{
    public const string PhoneMessage = "Enter a valid phone number.";
    public const string OrganizationMessage = "organization_id is required.";

    public static void Phone(Dictionary<string, string[]> errors, string field, string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone) || Phones.ToE164(phone) is null)
        {
            errors[field] = [PhoneMessage];
        }
    }

    public static void Organization(Dictionary<string, string[]> errors, Guid organizationId)
    {
        if (organizationId == Guid.Empty)
        {
            errors["organization_id"] = [OrganizationMessage];
        }
    }

    public static void Name(Dictionary<string, string[]> errors, string field, string? name)
    {
        if (name is { Length: > LoyaltyAuthService.MaxNameLength })
        {
            errors[field] = [$"Use at most {LoyaltyAuthService.MaxNameLength} characters."];
        }
    }

    public static void Code(Dictionary<string, string[]> errors, string? code)
    {
        if (!OtpRules.IsWellFormed(code))
        {
            errors["code"] = [$"Enter the {OtpRules.CodeLength}-digit code."];
        }
    }
}

/// <param name="OrganizationId">The retailer the customer joins; the app knows it before sign-in.</param>
public sealed record RegisterStartRequest(Guid OrganizationId, string Email, string Phone, string? FirstName = null, string? LastName = null) : ILoyaltyRequest
{
    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        Check.Organization(errors, OrganizationId);
        // BR-R01: email and phone required; names optional.
        if (string.IsNullOrWhiteSpace(Email) || Email.Length > LoyaltyAuthService.MaxEmailLength || !new EmailAddressAttribute().IsValid(Email))
        {
            errors["email"] = ["Enter a valid email address."];
        }
        Check.Phone(errors, "phone", Phone);
        Check.Name(errors, "first_name", FirstName);
        Check.Name(errors, "last_name", LastName);
        return errors;
    }
}

public sealed record LoginStartRequest(Guid OrganizationId, string Phone) : ILoyaltyRequest
{
    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        Check.Organization(errors, OrganizationId);
        Check.Phone(errors, "phone", Phone);
        return errors;
    }
}

public sealed record OtpVerifyRequest(Guid OrganizationId, string Phone, string Code) : ILoyaltyRequest
{
    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        Check.Organization(errors, OrganizationId);
        Check.Phone(errors, "phone", Phone);
        Check.Code(errors, Code);
        return errors;
    }
}

/// <param name="Phone">The phone the code was sent to, in E.164.</param>
/// <param name="ResendAt">When a new code can be requested.</param>
/// <param name="DemoCode">Only with the mock provider (never in production): the code, to show on screen.</param>
public sealed record OtpStartResponse(string Phone, DateTimeOffset ExpiresAt, DateTimeOffset ResendAt, string? DemoCode);

public sealed record CustomerTokenResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt, CustomerProfileResponse Customer);

public sealed record CustomerProfileResponse(
    Guid Id,
    string MemberCode,
    string Email,
    string Phone,
    string? FirstName,
    string? LastName,
    bool PushOptIn,
    bool LocationOptIn,
    CustomerStatus Status,
    DateTimeOffset CreatedAt);

/// <summary>Fields left out (or null) are unchanged; an empty name clears it.</summary>
public sealed record UpdateProfileRequest(
    string? FirstName = null,
    string? LastName = null,
    bool? PushOptIn = null,
    bool? LocationOptIn = null,
    string? PushToken = null) : ILoyaltyRequest
{
    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        Check.Name(errors, "first_name", FirstName);
        Check.Name(errors, "last_name", LastName);
        if (PushToken is { Length: > LoyaltyCustomerService.MaxPushTokenLength })
        {
            errors["push_token"] = [$"Use at most {LoyaltyCustomerService.MaxPushTokenLength} characters."];
        }
        return errors;
    }
}

public sealed record NextExpiryResponse(int Points, DateOnly Date);

/// <param name="Balance">Points the customer can spend now (points past their expiry date don't count).</param>
/// <param name="BalanceValueCents">What the balance is worth at the register.</param>
/// <param name="NextExpiry">The points that expire first and their local date; null with no points.</param>
public sealed record WalletResponse(int Balance, long BalanceValueCents, string MemberCode, NextExpiryResponse? NextExpiry);

/// <param name="Description">Customer wording, e.g. "Earned at Main Street".</param>
public sealed record ActivityItemResponse(
    string Id, LedgerEntryType Type, int Points, string Description, string? StoreName, DateTimeOffset OccurredAt);

public sealed record ActivityPageResponse(IReadOnlyList<ActivityItemResponse> Items, int Page, int PageSize, bool HasMore);

/// <param name="PointsPerEntry">Expired points per entry in this period (BR-F03).</param>
public sealed record RafflePeriodResponse(
    Guid RaffleId,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    RaffleStatus Status,
    long PrizeCents,
    int WinnersCount,
    int PointsPerEntry,
    int MyExpiredPoints,
    int MyEntries);

/// <param name="Points">Points added to the wallet when the prize was paid as points.</param>
/// <param name="VoucherCode">The code to show at the register when the prize is a voucher.</param>
public sealed record RaffleWinResponse(
    Guid RaffleId,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    long PrizeCents,
    PrizePayout Payout,
    int? Points,
    string? VoucherCode,
    DateTimeOffset? DrawnAt);

/// <param name="DisplayName">First name and last initial, e.g. "Aisha R.".</param>
public sealed record RecentWinnerResponse(
    Guid RaffleId,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    string DisplayName,
    long PrizeCents,
    DateTimeOffset? DrawnAt);

/// <param name="AwaitingDraw">Ended periods with my entries that haven't been drawn yet.</param>
/// <param name="PastWins">My own wins.</param>
/// <param name="RecentWinners">Every winner of the latest drawn periods, newest first, shown by first name and last initial.</param>
/// <param name="PointsPerEntry">The current period's points per entry.</param>
public sealed record RaffleOverviewResponse(
    RafflePeriodResponse? Current,
    IReadOnlyList<RafflePeriodResponse> AwaitingDraw,
    IReadOnlyList<RaffleWinResponse> PastWins,
    IReadOnlyList<RecentWinnerResponse> RecentWinners,
    int PointsPerEntry);

public sealed record NotificationResponse(
    Guid Id, NotificationType Type, string Title, string Body, JsonElement Data, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

public sealed record NotificationPageResponse(
    IReadOnlyList<NotificationResponse> Items, int UnreadCount, int Page, int PageSize, bool HasMore);

/// <summary>Entities and service results to API responses.</summary>
internal static class CustomerMappings
{
    public static CustomerProfileResponse ToResponse(this LoyaltyMember m) => new(
        m.CustomerId, m.MemberCode, m.Email, m.PhoneE164, m.FirstName, m.LastName, m.PushOptIn, m.LocationOptIn, m.Status, m.CreatedAt);

    public static OtpStartResponse ToResponse(this OtpStarted o) => new(o.PhoneE164, o.ExpiresAt, o.ResendAt, o.Code);

    public static WalletResponse ToResponse(this Wallet w) => new(
        w.Balance, w.BalanceValueCents, w.MemberCode,
        w.NextExpiry is { } next ? new NextExpiryResponse(next.Points, next.Date) : null);

    public static ActivityPageResponse ToResponse(this Page<ActivityItem> page) => new(
        page.Items.Select(i => new ActivityItemResponse(i.Id, i.Type, i.Points, i.Description, i.StoreName, i.OccurredAt)).ToList(),
        page.PageNumber, page.PageSize, page.HasMore);

    public static RaffleOverviewResponse ToResponse(this RaffleOverview o) => new(
        o.Current?.ToResponse(),
        o.AwaitingDraw.Select(p => p.ToResponse()).ToList(),
        o.PastWins.Select(w => new RaffleWinResponse(w.Raffle.Id, w.Raffle.PeriodStart, w.Raffle.PeriodEnd, w.Winner.PrizeCents,
            w.Winner.Payout, w.Points, w.Winner.VoucherCode, w.Raffle.DrawnAt)).ToList(),
        o.RecentWinners.Select(w => new RecentWinnerResponse(w.RaffleId, w.PeriodStart, w.PeriodEnd, w.PublicName,
            w.PrizeCents, w.DrawnAt)).ToList(),
        o.PointsPerEntry);

    public static NotificationResponse ToResponse(this Notification n) => new(
        n.Id, n.Type, n.Title, n.Body, JsonDocument.Parse(n.Data).RootElement.Clone(), n.CreatedAt, n.ReadAt);

    public static NotificationPageResponse ToResponse(this NotificationPage p) => new(
        p.Page.Items.Select(n => n.ToResponse()).ToList(), p.UnreadCount, p.Page.PageNumber, p.Page.PageSize, p.Page.HasMore);

    private static RafflePeriodResponse ToResponse(this RafflePeriodView p) => new(
        p.Raffle.Id, p.Raffle.PeriodStart, p.Raffle.PeriodEnd, p.Raffle.Status, p.Raffle.PrizeCents, p.Raffle.WinnersCount,
        p.Raffle.PointsPerEntry, p.MyExpiredPoints, p.MyEntries);
}

namespace UnifiedPOS.Domain.Loyalty.Errors;

/// <summary>Error codes returned to clients as <c>{"error": {"code": ...}}</c> (docs/05-architecture.md).</summary>
public static class ErrorCodes
{
    public const string ValidationError = "VALIDATION_ERROR";
    public const string NotFound = "NOT_FOUND";
    public const string EmailTaken = "EMAIL_TAKEN";
    public const string PhoneTaken = "PHONE_TAKEN";
    public const string OtpInvalid = "OTP_INVALID";
    public const string OtpExpired = "OTP_EXPIRED";
    public const string OtpTooManyAttempts = "OTP_TOO_MANY_ATTEMPTS";
    public const string CustomerNotFound = "CUSTOMER_NOT_FOUND";
    public const string AccountSuspended = "ACCOUNT_SUSPENDED";
    public const string InsufficientPoints = "INSUFFICIENT_POINTS";
    public const string InvalidRedemptionAmount = "INVALID_REDEMPTION_AMOUNT";
    public const string DuplicateTransaction = "DUPLICATE_TRANSACTION";
    public const string TransactionAlreadyVoided = "TRANSACTION_ALREADY_VOIDED";
    public const string RaffleNotReady = "RAFFLE_NOT_READY";
    public const string RaffleAlreadyDrawn = "RAFFLE_ALREADY_DRAWN";
    public const string ForbiddenStore = "FORBIDDEN_STORE";
    public const string SettingInvalid = "SETTING_INVALID";
    public const string OtpResendTooSoon = "OTP_RESEND_TOO_SOON";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string InternalError = "INTERNAL_ERROR";
}

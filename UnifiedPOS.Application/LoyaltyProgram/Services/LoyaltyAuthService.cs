using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Application.LoyaltyProgram.Providers;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;
using UnifiedPOS.Domain.Loyalty.Rules;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

/// <summary>
/// Customer sign-up and sign-in by one-time code (BR-R01 to BR-R04). Signing up links the loyalty profile to the
/// organization's POS customer with the same phone, or creates one. Issuing tokens is the API's job; this service
/// only proves who someone is.
/// </summary>
public sealed class LoyaltyAuthService(IUnitOfWork uow, IOtpProvider otp, TimeProvider clock, ILogger<LoyaltyAuthService> logger) : ILoyaltyAuthService
{
    public const int MaxNameLength = 100;
    public const int MaxEmailLength = 254;
    private const int MemberCodeAttempts = 5;
    private const int PhoneMatchCandidates = 10;
    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public async Task<OtpStarted> StartRegistrationAsync(Guid organizationId, RegistrationInput input, CancellationToken ct)
    {
        var phone = RequirePhone(input.Phone);
        var pending = new PendingRegistration(NormalizeEmail(input.Email), Clean(input.FirstName), Clean(input.LastName));
        // BR-R02: phone and email must be free. Checked again on verify, because someone may register meanwhile.
        await EnsureAvailableAsync(organizationId, phone, pending.Email, ct);
        return await StartAsync(organizationId, phone, OtpPurpose.Register, JsonSerializer.Serialize(pending, PayloadJson), ct);
    }

    public async Task<LoyaltyMember> VerifyRegistrationAsync(Guid organizationId, string phone, string code, CancellationToken ct)
    {
        var phoneE164 = RequirePhone(phone);
        var member = await uow.ExecuteAsync(async () =>
        {
            var challenge = await CheckCodeAsync(organizationId, phoneE164, OtpPurpose.Register, code, ct);
            if (challenge is null)
            {
                return null;
            }
            var pending = JsonSerializer.Deserialize<PendingRegistration>(challenge.Payload ?? "null", PayloadJson)
                ?? throw new InvalidOperationException($"OTP challenge {challenge.Id} has no registration payload.");
            await EnsureAvailableAsync(organizationId, phoneE164, pending.Email, ct);

            var now = clock.GetUtcNow();
            var memberCode = await NewMemberCodeAsync(organizationId, ct);
            var customer = await ClaimOrCreateCustomerAsync(organizationId, phoneE164, pending, memberCode, ct);
            var created = new LoyaltyMember
            {
                CustomerId = customer.Id,
                OrganizationId = organizationId,
                MemberCode = memberCode,
                PhoneE164 = phoneE164,
                Email = pending.Email,
                FirstName = pending.FirstName,
                LastName = pending.LastName,
                PhoneVerifiedAt = now,
                Status = CustomerStatus.Active,
                CreatedAt = now,
            };
            uow.LoyaltyMemberRepository.AddMember(created);
            challenge.ConsumedAt = now;
            return created;
        }, ct);

        if (member is null)
        {
            throw new DomainError(ErrorCodes.OtpInvalid, "That code is not right.");
        }
        logger.LogInformation("Customer {CustomerId} registered in organization {OrganizationId} with member code {MemberCode}",
            member.CustomerId, organizationId, member.MemberCode);
        return member;
    }

    public async Task<OtpStarted> StartLoginAsync(Guid organizationId, string phone, CancellationToken ct)
    {
        var phoneE164 = RequirePhone(phone);
        if (!await uow.LoyaltyMemberRepository.AnyMembersAsync(m => m.OrganizationId == organizationId && m.PhoneE164 == phoneE164, ct))
        {
            throw new DomainError(ErrorCodes.CustomerNotFound, "No account uses this phone number. Join instead.");
        }
        return await StartAsync(organizationId, phoneE164, OtpPurpose.Login, null, ct);
    }

    public async Task<LoyaltyMember> VerifyLoginAsync(Guid organizationId, string phone, string code, CancellationToken ct)
    {
        var phoneE164 = RequirePhone(phone);
        var member = await uow.ExecuteAsync(async () =>
        {
            var challenge = await CheckCodeAsync(organizationId, phoneE164, OtpPurpose.Login, code, ct);
            if (challenge is null)
            {
                return null;
            }
            var found = await uow.LoyaltyMemberRepository.FindMemberAsync(
                    m => m.OrganizationId == organizationId && m.PhoneE164 == phoneE164, ct, tracked: false)
                ?? throw new DomainError(ErrorCodes.CustomerNotFound, "No account uses this phone number.");
            challenge.ConsumedAt = clock.GetUtcNow();
            return found;
        }, ct);

        if (member is null)
        {
            throw new DomainError(ErrorCodes.OtpInvalid, "That code is not right.");
        }
        logger.LogInformation("Customer {CustomerId} signed in", member.CustomerId);
        return member;
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private async Task<OtpStarted> StartAsync(Guid organizationId, string phoneE164, OtpPurpose purpose, string? payload, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var challenge = await uow.ExecuteAsync(async () =>
        {
            var last = await uow.LoyaltyMemberRepository.FindLatestChallengeAsync(organizationId, phoneE164, purpose, ct);
            OtpRules.EnsureCanResend(last?.CreatedAt, now);

            var created = new OtpChallenge
            {
                Id = Guid.NewGuid(),
                OrganizationId = organizationId,
                PhoneE164 = phoneE164,
                Purpose = purpose,
                CodeHash = "",
                CreatedAt = now,
                ExpiresAt = OtpRules.ExpiresAt(now),
                Payload = payload,
            };
            var code = otp.CreateCode();
            created.CodeHash = HashOtp(created.Id, code);
            uow.LoyaltyMemberRepository.AddChallenge(created);
            return (Challenge: created, Code: code);
        }, ct);

        await otp.SendAsync(phoneE164, challenge.Code, ct);
        logger.LogInformation("OTP challenge {ChallengeId} ({Purpose}) sent by the {Provider} provider",
            challenge.Challenge.Id, purpose, otp.GetType().Name);
        return new OtpStarted(phoneE164, challenge.Challenge.ExpiresAt, OtpRules.ResendAt(now), otp.IsMock ? challenge.Code : null);
    }

    /// <summary>
    /// Checks the code against the latest challenge for the phone. A wrong code uses up one of the 5 attempts and
    /// returns null (the attempt is saved, so the caller reports the failure after the unit of work commits). The
    /// caller marks the challenge consumed when it saves its result.
    /// </summary>
    private async Task<OtpChallenge?> CheckCodeAsync(Guid organizationId, string phoneE164, OtpPurpose purpose, string code, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var challenge = await uow.LoyaltyMemberRepository.FindLatestChallengeAsync(organizationId, phoneE164, purpose, ct);
        OtpRules.EnsureUsable(challenge, now);

        var expected = Convert.FromHexString(challenge!.CodeHash);
        var actual = Convert.FromHexString(HashOtp(challenge.Id, code));
        if (OtpRules.IsWellFormed(code) && CryptographicOperations.FixedTimeEquals(expected, actual))
        {
            return challenge;
        }
        challenge.Attempts++;
        logger.LogInformation("OTP challenge {ChallengeId}: wrong code, attempt {Attempts} of {MaxAttempts}",
            challenge.Id, challenge.Attempts, OtpRules.MaxAttempts);
        return null;
    }

    private async Task EnsureAvailableAsync(Guid organizationId, string phoneE164, string email, CancellationToken ct)
    {
        if (await uow.LoyaltyMemberRepository.AnyMembersAsync(m => m.OrganizationId == organizationId && m.PhoneE164 == phoneE164, ct))
        {
            throw new DomainError(ErrorCodes.PhoneTaken, "This phone number already has an account. Sign in instead.");
        }
        if (await uow.LoyaltyMemberRepository.AnyMembersAsync(m => m.OrganizationId == organizationId && m.Email == email, ct))
        {
            throw new DomainError(ErrorCodes.EmailTaken, "This email already has an account. Sign in instead.");
        }
    }

    /// <summary>
    /// The POS customer with this phone that is not yet a member (oldest first), so the person keeps their purchase
    /// history; otherwise a new POS customer. Blank name or email on a claimed customer is filled in, nothing is overwritten.
    /// </summary>
    private async Task<Customer> ClaimOrCreateCustomerAsync(Guid organizationId, string phoneE164, PendingRegistration pending, string memberCode, CancellationToken ct)
    {
        var last4 = Phones.Last4(phoneE164);
        var candidates = await uow.CustomerRepository.ListCustomersAsync(
            x => x.OrganizationId == organizationId && x.DeletedOn == null && x.Phone != null && x.Phone.EndsWith(last4), PhoneMatchCandidates, ct);
        foreach (var candidate in candidates.Where(c => Phones.ToE164(c.Phone) == phoneE164).OrderBy(c => c.CreatedOn))
        {
            if (await uow.LoyaltyMemberRepository.AnyMembersAsync(m => m.CustomerId == candidate.Id, ct))
            {
                continue;
            }
            var changed = false;
            if (string.IsNullOrWhiteSpace(candidate.Email))
            {
                candidate.Email = pending.Email;
                changed = true;
            }
            if (string.IsNullOrWhiteSpace(candidate.Name) && FullName(pending) is { } name)
            {
                candidate.Name = name;
                changed = true;
            }
            if (changed)
            {
                candidate.Revision++;
            }
            logger.LogInformation("Customer {CustomerId} claimed by phone at loyalty sign-up", candidate.Id);
            return candidate;
        }

        var created = new Customer
        {
            OrganizationId = organizationId,
            Name = FullName(pending) ?? memberCode,
            Phone = phoneE164,
            Email = pending.Email,
        };
        uow.CustomerRepository.AddCustomer(created);
        return created;
    }

    private async Task<string> NewMemberCodeAsync(Guid organizationId, CancellationToken ct)
    {
        for (var i = 0; i < MemberCodeAttempts; i++)
        {
            var code = MemberCode.Generate();
            if (!await uow.LoyaltyMemberRepository.AnyMembersAsync(m => m.OrganizationId == organizationId && m.MemberCode == code, ct))
            {
                return code;
            }
        }
        throw new InvalidOperationException("Could not find an unused member code.");
    }

    private static string RequirePhone(string phone) =>
        Phones.ToE164(phone) ?? throw new DomainError(ErrorCodes.ValidationError, "Enter a valid phone number.");

    private static string? Clean(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    private static string? FullName(PendingRegistration pending)
    {
        var name = $"{pending.FirstName} {pending.LastName}".Trim();
        return name.Length == 0 ? null : name;
    }

    // Keyed by the challenge id, so equal codes give different hashes.
    private static string HashOtp(Guid challengeId, string code) =>
        Convert.ToHexString(HMACSHA256.HashData(challengeId.ToByteArray(), Encoding.UTF8.GetBytes(code)));

    private sealed record PendingRegistration(string Email, string? FirstName, string? LastName);
}

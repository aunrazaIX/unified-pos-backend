using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Loyalty;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Errors;

namespace UnifiedPOS.Tests.Loyalty;

public class LoyaltyAuthServiceTests
{
    private const string Phone = "+13465550123";

    private static RegistrationInput Join(string email = "Jane@Example.com", string phone = Phone) => new(email, phone, " Jane ", "Doe");

    private static async Task<LoyaltyMember> RegisterAsync(LoyaltyHarness h, Guid organizationId, RegistrationInput input)
    {
        await h.Auth.StartRegistrationAsync(organizationId, input, default);
        return await h.Auth.VerifyRegistrationAsync(organizationId, input.Phone, h.Otp.LastCode!, default);
    }

    private static async Task<DomainError> FailureOf(Func<Task> action) => await Assert.ThrowsAsync<DomainError>(action);

    [Fact]
    public async Task BR_R01_registration_creates_a_member_and_a_new_pos_customer()
    {
        using var h = new LoyaltyHarness();

        var member = await RegisterAsync(h, h.Organization.Id, Join());

        member.Email.Should().Be("jane@example.com");
        member.PhoneE164.Should().Be(Phone);
        member.FirstName.Should().Be("Jane");
        MemberCode.IsValid(member.MemberCode).Should().BeTrue();
        var customer = await h.Context.Set<Customer>().SingleAsync(c => c.Id == member.CustomerId);
        customer.OrganizationId.Should().Be(h.Organization.Id);
        customer.Name.Should().Be("Jane Doe");
        customer.Phone.Should().Be(Phone);
    }

    [Fact]
    public async Task Registration_claims_the_existing_pos_customer_with_the_same_phone()
    {
        using var h = new LoyaltyHarness();
        var existing = new Customer { OrganizationId = h.Organization.Id, Name = "Jane D.", Phone = "(346) 555-0123" };
        h.Context.Add(existing);
        await h.Context.SaveChangesAsync();
        h.Context.ChangeTracker.Clear();

        var member = await RegisterAsync(h, h.Organization.Id, Join());

        member.CustomerId.Should().Be(existing.Id);
        (await h.Context.Set<Customer>().CountAsync()).Should().Be(1);
        var claimed = await h.Context.Set<Customer>().SingleAsync();
        claimed.Name.Should().Be("Jane D.", "an existing name is never overwritten");
        claimed.Email.Should().Be("jane@example.com", "a blank email is filled in");
        claimed.Revision.Should().Be(2);
    }

    [Fact]
    public async Task Registration_never_claims_a_customer_of_another_organization()
    {
        using var h = new LoyaltyHarness();
        var other = await h.AddOrganizationAsync();
        var foreign = new Customer { OrganizationId = other.Id, Name = "Someone else", Phone = Phone };
        h.Context.Add(foreign);
        await h.Context.SaveChangesAsync();
        h.Context.ChangeTracker.Clear();

        var member = await RegisterAsync(h, h.Organization.Id, Join());

        member.CustomerId.Should().NotBe(foreign.Id);
        (await h.Context.Set<Customer>().CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task BR_R02_phone_and_email_are_unique_within_an_organization_only()
    {
        using var h = new LoyaltyHarness();
        await RegisterAsync(h, h.Organization.Id, Join());

        (await FailureOf(() => h.Auth.StartRegistrationAsync(h.Organization.Id, Join(email: "other@example.com"), default)))
            .Code.Should().Be(ErrorCodes.PhoneTaken);
        (await FailureOf(() => h.Auth.StartRegistrationAsync(h.Organization.Id, Join(email: "JANE@example.com", phone: "+13465550999"), default)))
            .Code.Should().Be(ErrorCodes.EmailTaken);

        var other = await h.AddOrganizationAsync();
        var member = await RegisterAsync(h, other.Id, Join());
        member.OrganizationId.Should().Be(other.Id);
    }

    [Fact]
    public async Task BR_R03_a_wrong_code_uses_an_attempt_and_five_attempts_lock_the_challenge()
    {
        using var h = new LoyaltyHarness();
        await h.Auth.StartRegistrationAsync(h.Organization.Id, Join(), default);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            (await FailureOf(() => h.Auth.VerifyRegistrationAsync(h.Organization.Id, Phone, "000000", default)))
                .Code.Should().Be(ErrorCodes.OtpInvalid);
            (await h.Context.Set<OtpChallenge>().AsNoTracking().SingleAsync()).Attempts.Should().Be(attempt, "the failed attempt is saved");
        }

        (await FailureOf(() => h.Auth.VerifyRegistrationAsync(h.Organization.Id, Phone, h.Otp.LastCode!, default)))
            .Code.Should().Be(ErrorCodes.OtpTooManyAttempts);
        (await h.Context.Set<LoyaltyMember>().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task BR_R03_a_code_expires_after_ten_minutes_and_cannot_be_asked_again_for_a_minute()
    {
        using var h = new LoyaltyHarness();
        await h.Auth.StartRegistrationAsync(h.Organization.Id, Join(), default);

        (await FailureOf(() => h.Auth.StartRegistrationAsync(h.Organization.Id, Join(), default)))
            .Code.Should().Be(ErrorCodes.OtpResendTooSoon);

        h.Clock.Advance(TimeSpan.FromMinutes(10));
        (await FailureOf(() => h.Auth.VerifyRegistrationAsync(h.Organization.Id, Phone, h.Otp.LastCode!, default)))
            .Code.Should().Be(ErrorCodes.OtpExpired);
        await h.Auth.StartRegistrationAsync(h.Organization.Id, Join(), default);
    }

    [Fact]
    public async Task A_code_works_once()
    {
        using var h = new LoyaltyHarness();
        await RegisterAsync(h, h.Organization.Id, Join());

        (await FailureOf(() => h.Auth.VerifyRegistrationAsync(h.Organization.Id, Phone, h.Otp.LastCode!, default)))
            .Code.Should().Be(ErrorCodes.OtpInvalid);
    }

    [Fact]
    public async Task Login_needs_a_registered_phone_in_that_organization_and_the_code_sent_to_it()
    {
        using var h = new LoyaltyHarness();
        var registered = await RegisterAsync(h, h.Organization.Id, Join());
        h.Clock.Advance(TimeSpan.FromMinutes(2));

        (await FailureOf(() => h.Auth.StartLoginAsync(h.Organization.Id, "+13465550999", default)))
            .Code.Should().Be(ErrorCodes.CustomerNotFound);
        var other = await h.AddOrganizationAsync();
        (await FailureOf(() => h.Auth.StartLoginAsync(other.Id, Phone, default)))
            .Code.Should().Be(ErrorCodes.CustomerNotFound);

        var started = await h.Auth.StartLoginAsync(h.Organization.Id, Phone, default);
        started.PhoneE164.Should().Be(Phone);
        var member = await h.Auth.VerifyLoginAsync(h.Organization.Id, Phone, h.Otp.LastCode!, default);
        member.CustomerId.Should().Be(registered.CustomerId);
    }

    [Fact]
    public async Task Login_with_a_wrong_code_fails_and_counts_the_attempt()
    {
        using var h = new LoyaltyHarness();
        await RegisterAsync(h, h.Organization.Id, Join());
        h.Clock.Advance(TimeSpan.FromMinutes(2));
        await h.Auth.StartLoginAsync(h.Organization.Id, Phone, default);

        (await FailureOf(() => h.Auth.VerifyLoginAsync(h.Organization.Id, Phone, "111111", default)))
            .Code.Should().Be(ErrorCodes.OtpInvalid);

        (await h.Context.Set<OtpChallenge>().AsNoTracking().OrderByDescending(c => c.CreatedAt).FirstAsync()).Attempts.Should().Be(1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12")]
    [InlineData("not a phone")]
    public async Task An_invalid_phone_is_a_validation_error(string phone)
    {
        using var h = new LoyaltyHarness();

        (await FailureOf(() => h.Auth.StartLoginAsync(h.Organization.Id, phone, default))).Code.Should().Be(ErrorCodes.ValidationError);
    }
}

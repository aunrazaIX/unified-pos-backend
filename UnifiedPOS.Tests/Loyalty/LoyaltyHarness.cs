using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedPOS.Application.Interfaces.HelperInterface;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Application.LoyaltyProgram.Providers;
using UnifiedPOS.Application.LoyaltyProgram.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Infrastructure;
using UnifiedPOS.Infrastructure.Databases;

namespace UnifiedPOS.Tests.Loyalty;

/// <summary>A clock the test moves by hand.</summary>
internal sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset now = start;
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(TimeSpan by) => now += by;
}

/// <summary>Records the code it was asked to send, so a test can read it like the customer would.</summary>
internal sealed class CapturingOtpProvider : IOtpProvider
{
    public bool IsMock => false;
    public string? LastCode { get; private set; }
    public string CreateCode() => "482913";
    public Task SendAsync(string phoneE164, string code, CancellationToken cancellationToken)
    {
        LastCode = code;
        return Task.CompletedTask;
    }
}

/// <summary>Real repositories on an InMemory database; InMemory has no transactions, so the unit of work only saves.</summary>
internal sealed class InMemoryUnitOfWork(POSContext context) : IUnitOfWork
{
    private readonly UnitOfWork inner = new(context);
    public IStoreImageStorage StoreImageStorage => inner.StoreImageStorage;
    public IAlphaRepository AlphaRepository => inner.AlphaRepository;
    public IOrganizationRepository OrganizationRepository => inner.OrganizationRepository;
    public IUserRepository UserRepository => inner.UserRepository;
    public ICatalogRepository CatalogRepository => inner.CatalogRepository;
    public ICustomerRepository CustomerRepository => inner.CustomerRepository;
    public IRegisterRepository RegisterRepository => inner.RegisterRepository;
    public ICheckoutRepository CheckoutRepository => inner.CheckoutRepository;
    public ISalesRepository SalesRepository => inner.SalesRepository;
    public IAuditRepository AuditRepository => inner.AuditRepository;
    public IOperationRepository OperationRepository => inner.OperationRepository;
    public IOutboxRepository OutboxRepository => inner.OutboxRepository;
    public IReportRepository ReportRepository => inner.ReportRepository;
    public ILoyaltyMemberRepository LoyaltyMemberRepository => inner.LoyaltyMemberRepository;
    public ILoyaltyPointsRepository LoyaltyPointsRepository => inner.LoyaltyPointsRepository;
    public ILoyaltyProgramRepository LoyaltyProgramRepository => inner.LoyaltyProgramRepository;
    public ILoyaltySalesRepository LoyaltySalesRepository => inner.LoyaltySalesRepository;
    public ILoyaltyAdminRepository LoyaltyAdminRepository => inner.LoyaltyAdminRepository;
    public Task SaveChangesAsync(CancellationToken ct = default) => inner.SaveChangesAsync(ct);

    public async Task<T> ExecuteAsync<T>(Func<Task<T>> action, CancellationToken ct = default)
    {
        context.ChangeTracker.Clear();
        try
        {
            var result = await action();
            await context.SaveChangesAsync(ct);
            return result;
        }
        catch
        {
            context.ChangeTracker.Clear();
            throw;
        }
    }
}

/// <summary>The signed-in staff member the services read from the request.</summary>
internal sealed record TestRequestContext(Guid UserId, Guid OrganizationId, UserRole Role, Guid SessionId = default) : IRequestContext
{
    public Guid? RegisterId => null;
}

internal sealed class LoyaltyHarness : IDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    public POSContext Context { get; } = new(new DbContextOptionsBuilder<POSContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    public IUnitOfWork UnitOfWork { get; }
    public TestClock Clock { get; } = new(Start);
    public CapturingOtpProvider Otp { get; } = new();
    public Organization Organization { get; } = new() { Name = "Retailer", Currency = "USD" };

    public LoyaltyHarness()
    {
        UnitOfWork = new InMemoryUnitOfWork(Context);
        Context.Add(Organization);
        Context.SaveChanges();
        Context.ChangeTracker.Clear();
    }

    public LoyaltyAuthService Auth => new(UnitOfWork, Otp, Clock, NullLogger<LoyaltyAuthService>.Instance);

    public LoyaltyCustomerService Customers => new(
        UnitOfWork, new LoyaltyLedgerService(UnitOfWork, Clock), new LoyaltySettingsService(UnitOfWork), Clock,
        NullLogger<LoyaltyCustomerService>.Instance);

    public LoyaltyNotificationService Notifications => new(UnitOfWork, new InAppOnlyPushProvider(NullLogger<InAppOnlyPushProvider>.Instance), Clock, NullLogger<LoyaltyNotificationService>.Instance);

    /// <summary>The register service as the given staff member of <paramref name="organizationId"/> (this harness's organization by default).</summary>
    public LoyaltyRegisterService RegisterAs(Guid userId, UserRole role, Guid? organizationId = null, Guid sessionId = default) => new(
        UnitOfWork, new TestRequestContext(userId, organizationId ?? Organization.Id, role, sessionId),
        new LoyaltyLedgerService(UnitOfWork, Clock), new LoyaltySettingsService(UnitOfWork), Notifications, Clock,
        NullLogger<LoyaltyRegisterService>.Instance);

    public LoyaltyProgramAdminService ProgramAdminAs(Guid userId, UserRole role, Guid? organizationId = null, Guid sessionId = default) => new(
        UnitOfWork, new TestRequestContext(userId, organizationId ?? Organization.Id, role, sessionId),
        new LoyaltyLedgerService(UnitOfWork, Clock), new LoyaltySettingsService(UnitOfWork), Jobs, Clock,
        NullLogger<LoyaltyProgramAdminService>.Instance);

    public LoyaltyCustomerAdminService CustomerAdminAs(Guid userId, UserRole role, Guid? organizationId = null) => new(
        UnitOfWork, new TestRequestContext(userId, organizationId ?? Organization.Id, role),
        new LoyaltyLedgerService(UnitOfWork, Clock), new LoyaltySettingsService(UnitOfWork), Customers, Clock,
        NullLogger<LoyaltyCustomerAdminService>.Instance);

    public LoyaltyRefundService RefundsAs(Guid userId, UserRole role, Guid sessionId = default) => new(
        UnitOfWork, new TestRequestContext(userId, Organization.Id, role, sessionId),
        new LoyaltyLedgerService(UnitOfWork, Clock), new LoyaltySettingsService(UnitOfWork), Clock,
        NullLogger<LoyaltyRefundService>.Instance);

    private LoyaltyLedgerService Ledger => new(UnitOfWork, Clock);
    private LoyaltySettingsService Settings => new(UnitOfWork);

    public LoyaltyRafflePeriodService RafflePeriods => new(UnitOfWork, Settings, Clock, NullLogger<LoyaltyRafflePeriodService>.Instance);

    public LoyaltyExpiryService Expiry => new(UnitOfWork, Ledger, RafflePeriods, Settings, Notifications, Clock, NullLogger<LoyaltyExpiryService>.Instance);

    public LoyaltyJobRunner Jobs => new(UnitOfWork, Expiry, RafflePeriods, Clock, NullLogger<LoyaltyJobRunner>.Instance);

    public LoyaltyCatalogService Catalog => new(UnitOfWork, Settings, Notifications, Clock, NullLogger<LoyaltyCatalogService>.Instance);

    public LoyaltyRaffleAdminService RafflesAs(Guid userId, UserRole role) => new(
        UnitOfWork, new TestRequestContext(userId, Organization.Id, role), Ledger, Settings, Notifications, Clock,
        NullLogger<LoyaltyRaffleAdminService>.Instance);

    public LoyaltyPromotionAdminService PromotionsAs(Guid userId, UserRole role) => new(
        UnitOfWork, new TestRequestContext(userId, Organization.Id, role), NullLogger<LoyaltyPromotionAdminService>.Instance);

    /// <summary>A scheduler whose jobs run against this harness's database and clock.</summary>
    public LoyaltyJobScheduler Scheduler()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(UnitOfWork);
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<IPushProvider>(new InAppOnlyPushProvider(NullLogger<InAppOnlyPushProvider>.Instance));
        services.AddScoped<LoyaltySettingsService>();
        services.AddScoped<LoyaltyLedgerService>();
        services.AddScoped<LoyaltyNotificationService>();
        services.AddScoped<LoyaltyRafflePeriodService>();
        services.AddScoped<LoyaltyExpiryService>();
        services.AddScoped<LoyaltyJobRunner>();
        var provider = services.BuildServiceProvider();
        return new LoyaltyJobScheduler(provider.GetRequiredService<IServiceScopeFactory>(), Clock, NullLogger<LoyaltyJobScheduler>.Instance);
    }

    /// <summary>A signed-in session of a manager, with the store they selected.</summary>
    public async Task<Guid> AddSessionAsync(Guid userId, Guid storeId)
    {
        var session = new Session { UserId = userId, SelectedStoreId = storeId, ExpiresOn = DateTime.UtcNow.AddHours(8) };
        Context.Add(session);
        await Context.SaveChangesAsync();
        Context.ChangeTracker.Clear();
        return session.Id;
    }

    public async Task<Location> AddStoreAsync(Guid? organizationId = null, string name = "Main Street", bool active = true)
    {
        var store = new Location { OrganizationId = organizationId ?? Organization.Id, Name = name, IsActive = active };
        Context.Add(store);
        await Context.SaveChangesAsync();
        Context.ChangeTracker.Clear();
        return store;
    }

    public async Task<User> AddStaffAsync(UserRole role, params Guid[] storeIds)
    {
        var id = Guid.NewGuid();
        var user = new User
        {
            Id = id, OrganizationId = Organization.Id, DisplayName = role.ToString(), UserName = $"{role}-{id:N}",
            NormalizedUserName = $"{role}-{id:N}".ToUpperInvariant(), Role = role, IsActive = true,
            Locations = storeIds.Select(s => new UserLocation { UserId = id, LocationId = s }).ToList(),
        };
        Context.Add(user);
        await Context.SaveChangesAsync();
        Context.ChangeTracker.Clear();
        return user;
    }

    public async Task<LoyaltyMember> AddMemberAsync(Guid? organizationId = null, string phone = "+13465550123", string email = "jane@example.com")
    {
        var org = organizationId ?? Organization.Id;
        var input = new RegistrationInput(email, phone, "Jane", "Doe");
        await Auth.StartRegistrationAsync(org, input, default);
        return await Auth.VerifyRegistrationAsync(org, phone, Otp.LastCode!, default);
    }

    public async Task<Organization> AddOrganizationAsync()
    {
        var other = new Organization { Name = "Other retailer", Currency = "USD" };
        Context.Add(other);
        await Context.SaveChangesAsync();
        Context.ChangeTracker.Clear();
        return other;
    }

    public void Dispose() => Context.Dispose();
}

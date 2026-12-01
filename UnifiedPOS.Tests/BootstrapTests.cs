using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Infrastructure.Bootstrap;
using UnifiedPOS.Infrastructure.Databases;
using Xunit;

namespace UnifiedPOS.Tests;

public class BootstrapTests
{
    [Fact]
    public void NewPlatformAdminSeedUsesRequestedDefaultPassword()
    {
        var options = new BootstrapOptions
        {
            Enabled = true, AllowProduction = true,
            Role = UnifiedPOS.Domain.Enums.UserRole.PlatformAdmin,
            OrganizationName = "UnifiedPOS Platform", Currency = "PKR", OwnerUserName = "platform.admin"
        };
        Assert.Equal("Test4321#", options.OwnerPassword);
        Assert.True(options.IsValid());
        options.OwnerPassword = "an-explicit-password";
        Assert.Equal("an-explicit-password", options.OwnerPassword);
        Assert.Empty(new BootstrapOptions().OwnerPassword);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlatformAdminSeedUsesCommonPasswordPolicy(bool legacyShortPasswordFlag)
    {
        var options = ValidOptions();
        options.Role = UnifiedPOS.Domain.Enums.UserRole.PlatformAdmin;
        options.OwnerUserName = "platform.admin";
        options.OwnerPassword = "Test4321#";
        options.AllowProduction = true;
        options.AllowDevelopmentShortPassword = legacyShortPasswordFlag;
        Assert.True(options.IsValid());
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(8, false)]
    [InlineData(9, true)]
    [InlineData(11, true)]
    [InlineData(12, true)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void EnabledBootstrapEnforcesPasswordPolicy(int length, bool expected)
    {
        var options = ValidOptions();
        options.OwnerPassword = new string('x', length);
        Assert.Equal(expected, options.IsValid());
    }

    [Fact]
    public async Task DisabledBootstrapDoesNotAccessDatabase()
    {
        using var context = new POSContext(new DbContextOptionsBuilder<POSContext>().UseSqlServer().Options);
        await new OwnerProvisioner(context, new PasswordHasher<User>(), NullLogger<OwnerProvisioner>.Instance)
            .ProvisionAsync(new BootstrapOptions(), false);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ProductionBootstrapRequiresExplicitOptIn()
    {
        using var context = new POSContext(new DbContextOptionsBuilder<POSContext>().UseSqlServer().Options);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OwnerProvisioner(context, new PasswordHasher<User>(), NullLogger<OwnerProvisioner>.Instance)
                .ProvisionAsync(ValidOptions(), false));
    }

    [Fact]
    public void MissingConfigurationFailsValidation()
    {
        Assert.False(new BootstrapOptions { Enabled = true }.IsValid());
    }

    [SqlServerFact]
    public async Task NewDatabaseSeedsDefaultPlatformPasswordWithoutResettingExistingAccounts()
    {
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_SQLSERVER"))
            { InitialCatalog = "UnifiedPOS_BootstrapDefaultTest_" + Guid.NewGuid().ToString("N") };
        await using var context = new POSContext(new DbContextOptionsBuilder<POSContext>().UseSqlServer(connection.ConnectionString).Options);
        try
        {
            await context.Database.MigrateAsync();
            var options = new BootstrapOptions
            {
                Enabled = true, AllowProduction = true,
                Role = UnifiedPOS.Domain.Enums.UserRole.PlatformAdmin,
                OrganizationName = "UnifiedPOS Platform", Currency = "PKR", OwnerUserName = "platform.admin"
            };
            var hasher = new PasswordHasher<User>();
            var seed = new OwnerProvisioner(context, hasher, NullLogger<OwnerProvisioner>.Instance);
            await seed.ProvisionAsync(options, false);
            context.ChangeTracker.Clear();
            var user = await context.Set<User>().SingleAsync();
            Assert.NotEqual(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, user.PasswordHash, "Test4321#"));
            user.PasswordHash = hasher.HashPassword(user, "a-changed-password");
            await context.SaveChangesAsync();
            var changedHash = user.PasswordHash;
            await seed.ProvisionAsync(options, false);
            context.ChangeTracker.Clear();
            Assert.Equal(changedHash, (await context.Set<User>().SingleAsync()).PasswordHash);
            Assert.Equal(1, await context.Set<Organization>().CountAsync());
        }
        finally { await context.Database.EnsureDeletedAsync(); }
    }

    private static BootstrapOptions ValidOptions() => new()
    {
        Enabled = true, OrganizationName = "Test organization", Currency = "PKR",
        OwnerUserName = "owner@example.test", OwnerPassword = new string('x', 12)
    };
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UnifiedPOS.Infrastructure;
using UnifiedPOS.Infrastructure.Databases;
using UnifiedPOS.Infrastructure.Storage;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using Xunit;

namespace UnifiedPOS.Tests;

public class DatabaseConfigurationTests
{
    [Fact]
    public void ProductionUnitOfWorkUsesLocalImageStorage()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:POSConnection"] = "Server=localhost;Database=UnifiedPOS;Encrypt=True",
            ["StoreImages:RootPath"] = "UploadAttachments"
        }).Build();
        using var provider = new ServiceCollection().AddLogging().AddInfrastructureLayer(configuration).BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<LocalStoreImageStorage>(scope.ServiceProvider.GetRequiredService<IUnitOfWork>().StoreImageStorage);
    }

    [Fact]
    public void AppsettingsConnectionCombinesWithSeparateCredentials()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:POSConnection"] = "Server=localhost;Database=UnifiedPOS;Encrypt=True",
            ["DatabaseCredentials:UserId"] = "test-user",
            ["DatabaseCredentials:Password"] = "test-only-password"
        }).Build();
        var services = new ServiceCollection().AddInfrastructureLayer(configuration);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(scope.ServiceProvider.GetRequiredService<POSContext>().Database.GetConnectionString());
        Assert.Equal("UnifiedPOS", connection.InitialCatalog);
        Assert.Equal("test-user", connection.UserID);
        Assert.Equal("test-only-password", connection.Password);
        Assert.True(connection.Encrypt == Microsoft.Data.SqlClient.SqlConnectionEncryptOption.Mandatory);
    }

    [Fact]
    public void CompleteConnectionOverrideKeepsItsOwnCredentials()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:POSConnection"] = "Server=localhost;Database=Override;User Id=override;Password=test-only-password",
            ["DatabaseCredentials:UserId"] = "other",
            ["DatabaseCredentials:Password"] = "other-test-password"
        }).Build();
        using var provider = new ServiceCollection().AddInfrastructureLayer(configuration).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(scope.ServiceProvider.GetRequiredService<POSContext>().Database.GetConnectionString());
        Assert.Equal("Override", connection.InitialCatalog);
        Assert.Equal("override", connection.UserID);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Infrastructure.Databases;
using UnifiedPOS.Infrastructure.Storage;

namespace UnifiedPOS.Infrastructure
{
    public static class InfrastructureLayer
    {
        public static IServiceCollection AddInfrastructureLayer(this IServiceCollection services, IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("POSConnection");
            if (string.IsNullOrWhiteSpace(connectionString)) throw new InvalidOperationException("ConnectionStrings:POSConnection is required.");
            var sqlConnection = new SqlConnectionStringBuilder(connectionString);
            if (!sqlConnection.IntegratedSecurity && string.IsNullOrEmpty(sqlConnection.UserID) && string.IsNullOrEmpty(sqlConnection.Password))
            {
                var userId = configuration["DatabaseCredentials:UserId"];
                var password = configuration["DatabaseCredentials:Password"];
                if (userId != null || password != null)
                {
                    if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrEmpty(password))
                        throw new InvalidOperationException("SQL authentication requires DatabaseCredentials:UserId and DatabaseCredentials:Password from a secret provider.");
                    sqlConnection.UserID = userId;
                    sqlConnection.Password = password;
                }
            }
            connectionString = sqlConnection.ConnectionString;
            services.AddDbContext<POSContext>(options => options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));
            services.AddOptions<StoreImageStorageOptions>().Bind(configuration.GetSection(StoreImageStorageOptions.SectionName))
                .ValidateDataAnnotations()
                .Validate(options => !string.IsNullOrWhiteSpace(options.RootPath), "StoreImages:RootPath is required.")
                .ValidateOnStart();
            services.AddScoped<LocalStoreImageStorage>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();
            return services;
        }
    }
}

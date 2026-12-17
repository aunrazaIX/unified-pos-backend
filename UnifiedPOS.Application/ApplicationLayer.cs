using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UnifiedPOS.Application.LoyaltyProgram.Services;
using UnifiedPOS.Application.Interfaces.ServiceInterface;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;

namespace UnifiedPOS.Application
{
    public static class ApplicationLayer
    {
        private static IServiceCollection AddLoyaltyServices(this IServiceCollection services)
        {
            services.TryAddSingleton(TimeProvider.System);
            services.AddScoped<LoyaltySettingsService>();
            services.AddScoped<LoyaltyLedgerService>();
            services.AddScoped<ILoyaltyAuthService, LoyaltyAuthService>();
            services.AddScoped<ILoyaltyCustomerService, LoyaltyCustomerService>();
            services.AddScoped<LoyaltyNotificationService>();
            services.AddScoped<ILoyaltyRegisterService, LoyaltyRegisterService>();
            services.AddScoped<ILoyaltyProgramAdminService, LoyaltyProgramAdminService>();
            services.AddScoped<ILoyaltyCustomerAdminService, LoyaltyCustomerAdminService>();
            services.AddScoped<ILoyaltyRefundService, LoyaltyRefundService>();
            services.AddScoped<ILoyaltyRaffleAdminService, LoyaltyRaffleAdminService>();
            services.AddScoped<ILoyaltyPromotionAdminService, LoyaltyPromotionAdminService>();
            services.AddScoped<ILoyaltyCatalogService, LoyaltyCatalogService>();
            services.AddScoped<LoyaltyRafflePeriodService>();
            services.AddScoped<LoyaltyExpiryService>();
            services.AddScoped<LoyaltyJobRunner>();
            services.TryAddSingleton<LoyaltyJobScheduler>();
            return services;
        }

        public static IServiceCollection AddApplicationLayer(this IServiceCollection services)
        {
            services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
            services.AddScoped<IAlphaService, AlphaService>();
            services.AddScoped<IAuthService, AuthService>();
            services.AddScoped<IUserService, UserService>();
            services.AddScoped<IOrganizationService, OrganizationService>();
            services.AddScoped<ICatalogService, CatalogService>();
            services.AddScoped<IRegisterService, RegisterService>();
            services.AddScoped<ICheckoutService, CheckoutService>();
            services.AddScoped<ISalesService, SalesService>();
            services.AddScoped<ICustomerService, CustomerService>();
            services.AddScoped<IReportService, ReportService>();
            services.AddScoped<IPosService, PosService>();
            services.AddLoyaltyServices();
            return services;
        }
    }
}

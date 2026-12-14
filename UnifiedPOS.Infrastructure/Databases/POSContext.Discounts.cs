using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Domain.Entities;

namespace UnifiedPOS.Infrastructure.Databases;

public partial class POSContext
{
    private static void ConfigureDiscounts(ModelBuilder model)
    {
        model.Entity<Product>().HasAlternateKey(x => new { x.Id, x.OrganizationId });
        model.Entity<Category>().HasAlternateKey(x => new { x.Id, x.OrganizationId });
        var discount = model.Entity<DiscountConfiguration>();
        discount.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
        discount.HasAlternateKey(x => new { x.Id, x.OrganizationId });
        discount.Property(x => x.Name).HasMaxLength(100);
        discount.Property(x => x.Type).HasMaxLength(32);
        discount.Property(x => x.Currency).HasMaxLength(3);
        discount.Property(x => x.State).HasMaxLength(16);
        discount.Property(x => x.Coupon).HasMaxLength(64);
        discount.Property(x => x.Revision).IsConcurrencyToken();
        discount.Property(x => x.ConfigurationJson).HasMaxLength(65536);
        discount.HasIndex(x => new { x.OrganizationId, x.Coupon }).IsUnique().HasFilter("[Coupon] IS NOT NULL");
        discount.HasIndex(x => new { x.OrganizationId, x.Name, x.Id });
        discount.ToTable("DiscountConfiguration", t => t.HasCheckConstraint("CK_DiscountConfiguration_State", "[Revision] > 0 AND [State] IN ('draft','configured','active','paused','archived') AND ISJSON([ConfigurationJson]) = 1"));

        var version = model.Entity<DiscountConfigurationVersion>();
        version.HasOne<DiscountConfiguration>().WithMany().HasForeignKey(x => new { x.DiscountId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
        version.Property(x => x.ConfigurationJson).HasMaxLength(65536);
        version.Property(x => x.State).HasMaxLength(16);
        version.HasIndex(x => new { x.DiscountId, x.Revision }).IsUnique();
        version.ToTable("DiscountConfigurationVersion", t => t.HasCheckConstraint("CK_DiscountConfigurationVersion_Values", "[Revision] > 0 AND [State] IN ('draft','configured','active','paused','archived') AND ISJSON([ConfigurationJson]) = 1"));

        var policy = model.Entity<DiscountExclusionPolicy>();
        policy.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
        policy.HasAlternateKey(x => new { x.Id, x.OrganizationId });
        policy.HasIndex(x => x.OrganizationId).IsUnique();
        policy.Property(x => x.Revision).IsConcurrencyToken();
        policy.Property(x => x.ProductIdsJson).HasMaxLength(20000);
        policy.ToTable("DiscountExclusionPolicy", t => t.HasCheckConstraint("CK_DiscountExclusionPolicy_Values", "[Revision] > 0 AND ISJSON([ProductIdsJson]) = 1"));

        var policyVersion = model.Entity<DiscountExclusionPolicyVersion>();
        policyVersion.HasOne<DiscountExclusionPolicy>().WithMany().HasForeignKey(x => new { x.PolicyId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
        policyVersion.Property(x => x.ProductIdsJson).HasMaxLength(20000);
        policyVersion.HasIndex(x => new { x.PolicyId, x.Revision }).IsUnique();
        policyVersion.ToTable("DiscountExclusionPolicyVersion", t => t.HasCheckConstraint("CK_DiscountExclusionPolicyVersion_Values", "[Revision] > 0 AND ISJSON([ProductIdsJson]) = 1"));

        var reference = model.Entity<DiscountReference>();
        reference.Property(x => x.Kind).HasMaxLength(32);
        reference.HasOne<DiscountConfiguration>().WithMany().HasForeignKey(x => new { x.DiscountId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
        reference.HasOne<DiscountExclusionPolicy>().WithMany().HasForeignKey(x => new { x.PolicyId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
        reference.HasOne<Product>().WithMany().HasForeignKey(x => new { x.ProductId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
        reference.HasOne<Category>().WithMany().HasForeignKey(x => new { x.CategoryId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
        reference.HasOne<Location>().WithMany().HasForeignKey(x => new { x.StoreId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
        reference.HasIndex(x => new { x.DiscountId, x.Kind, x.ProductId }).IsUnique().HasFilter("[DiscountId] IS NOT NULL AND [ProductId] IS NOT NULL");
        reference.HasIndex(x => new { x.DiscountId, x.Kind, x.CategoryId }).IsUnique().HasFilter("[DiscountId] IS NOT NULL AND [CategoryId] IS NOT NULL");
        reference.HasIndex(x => new { x.DiscountId, x.Kind, x.StoreId }).IsUnique().HasFilter("[DiscountId] IS NOT NULL AND [StoreId] IS NOT NULL");
        reference.HasIndex(x => new { x.PolicyId, x.ProductId }).IsUnique().HasFilter("[PolicyId] IS NOT NULL AND [ProductId] IS NOT NULL");
        reference.ToTable("DiscountReference", t => t.HasCheckConstraint("CK_DiscountReference_Shape", "(([DiscountId] IS NOT NULL AND [PolicyId] IS NULL AND [Kind] <> 'global-product') OR ([DiscountId] IS NULL AND [PolicyId] IS NOT NULL AND [Kind] = 'global-product')) AND (([ProductId] IS NOT NULL AND [CategoryId] IS NULL AND [StoreId] IS NULL AND [Kind] IN ('qualifying-product','qualifying-excluded-product','reward-product','reward-excluded-product','global-product')) OR ([CategoryId] IS NOT NULL AND [ProductId] IS NULL AND [StoreId] IS NULL AND [Kind] IN ('qualifying-category','qualifying-excluded-category','reward-category','reward-excluded-category')) OR ([StoreId] IS NOT NULL AND [ProductId] IS NULL AND [CategoryId] IS NULL AND [Kind] = 'store'))"));
    }
}

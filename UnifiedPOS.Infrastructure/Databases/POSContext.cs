using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Domain.Entities;

namespace UnifiedPOS.Infrastructure.Databases
{
    public partial class POSContext(DbContextOptions<POSContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var entityTypes = typeof(Entity).Assembly.GetTypes().Where(t => !t.IsAbstract && typeof(Entity).IsAssignableFrom(t));
            foreach (var type in entityTypes)
            {
                var entity = modelBuilder.Entity(type);
                entity.HasKey(nameof(Entity.Id));
                // IDs are assigned by Entity; new navigation children must be inserted.
                entity.Property(nameof(Entity.Id)).ValueGeneratedNever();
                entity.Property(nameof(Entity.Version)).IsRowVersion();
                foreach (var property in type.GetProperties().Where(p => p.PropertyType == typeof(string)))
                    entity.Property(property.Name).HasMaxLength(1000);
                foreach (var property in type.GetProperties().Where(p => p.PropertyType == typeof(decimal) || p.PropertyType == typeof(decimal?)))
                    entity.Property(property.Name).HasPrecision(19, 4);
            }
            modelBuilder.Entity<Location>().Property(x => x.GoogleMapsUrl).HasMaxLength(2048);
            modelBuilder.Entity<Location>().HasMany(x => x.LocationImages).WithOne().HasForeignKey(x => x.StoreId);
            modelBuilder.Entity<StoreLocationImage>().HasOne<StoreImageFile>().WithOne().HasForeignKey<StoreLocationImage>(x => x.Id);
            modelBuilder.Entity<StoreLocationImage>().HasIndex(x => new { x.StoreId, x.DisplayOrder }).IsUnique();
            modelBuilder.Entity<StoreLocationImage>().ToTable("StoreLocationImage", t => t.HasCheckConstraint("CK_StoreLocationImage_Limits", "[DisplayOrder] BETWEEN 0 AND 7 AND [SizeBytes] BETWEEN 1 AND 5242880 AND [Width] BETWEEN 1 AND 8192 AND [Height] BETWEEN 1 AND 8192 AND CAST([Width] AS bigint) * [Height] <= 16000000 AND [ContentType] IN ('image/jpeg','image/png')"));
            modelBuilder.Entity<Location>().HasAlternateKey(x => new { x.Id, x.OrganizationId });
            modelBuilder.Entity<Register>().HasAlternateKey(x => new { x.Id, x.LocationId });
            modelBuilder.Entity<User>().HasAlternateKey(x => new { x.Id, x.OrganizationId });
            modelBuilder.Entity<Location>().ToTable("Location", table => table.HasCheckConstraint("CK_Location_AlphaTax", "[TaxRateBasisPoints] BETWEEN 0 AND 10000 AND [TaxMode] IN (0,1) AND [TaxConfigurationRevision] >= 0"));
            modelBuilder.Entity<CheckoutDraft>().ToTable("CheckoutDraft", table => table.HasCheckConstraint("CK_CheckoutDraft_Tax", "[SubtotalCents] BETWEEN 0 AND 10000000000 AND [TaxAmountCents] BETWEEN 0 AND 10000000000 AND [SubtotalCents] + [TaxAmountCents] = [TotalCents] AND [TaxRateBasisPoints] BETWEEN 0 AND 10000 AND [TaxMode] IN (0,1) AND [AppliedTaxConfigurationRevision] >= 0 AND ([TaxEnabled] = 1 OR ([TaxAmountCents] = 0 AND [TaxRateBasisPoints] = 0))"));
            modelBuilder.Entity<CheckoutQuote>().Property(x => x.Fingerprint).HasMaxLength(64);
            modelBuilder.Entity<CheckoutQuote>().HasIndex(x => x.ExpiresOn);
            modelBuilder.Entity<CheckoutDraft>().HasOne<Location>().WithMany().HasForeignKey(x => new { x.StoreId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
            modelBuilder.Entity<CheckoutDraft>().HasOne<Register>().WithMany().HasForeignKey(x => new { x.RegisterId, x.StoreId }).HasPrincipalKey(x => new { x.Id, x.LocationId });
            modelBuilder.Entity<CheckoutDraft>().HasOne<User>().WithMany().HasForeignKey(x => new { x.CashierId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
            modelBuilder.Entity<CheckoutDraft>().ToTable("CheckoutDraft", table => table.HasCheckConstraint("CK_CheckoutDraft_Amounts", "[TotalCents] >= 0 AND [TotalCents] <= 10000000000 AND [PlannedCashCents] >= 0 AND [PlannedCardCents] >= 0 AND [PlannedCashCents] + [PlannedCardCents] = [TotalCents] AND [Revision] > 0"));
            modelBuilder.Entity<CheckoutDraftLine>().ToTable("CheckoutDraftLine", table => table.HasCheckConstraint("CK_CheckoutDraftLine_Values", "[Quantity] BETWEEN 1 AND 999 AND [UnitPriceCents] BETWEEN 0 AND 10000000000"));
            modelBuilder.Entity<Session>().HasOne<Location>().WithMany().HasForeignKey(x => x.SelectedStoreId);
            modelBuilder.Entity<Product>().HasOne<Location>().WithMany().HasForeignKey(x => x.SubmittedAtLocationId);
            modelBuilder.Entity<Product>().Property(x => x.NormalizedName).HasMaxLength(800);
            modelBuilder.Entity<Product>().HasIndex(x => new { x.OrganizationId, x.NormalizedName }).IsUnique().HasFilter("[NormalizedName] IS NOT NULL");
            modelBuilder.Entity<CheckoutDraft>().HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            modelBuilder.Entity<CheckoutDraft>().HasOne<Location>().WithMany().HasForeignKey(x => x.StoreId);
            modelBuilder.Entity<CheckoutDraft>().HasOne<Register>().WithMany().HasForeignKey(x => x.RegisterId);
            modelBuilder.Entity<CheckoutDraft>().HasOne<User>().WithMany().HasForeignKey(x => x.CashierId);
            modelBuilder.Entity<CheckoutDraft>().Property(x => x.Revision).IsConcurrencyToken();
            modelBuilder.Entity<CheckoutDraft>().Property(x => x.Currency).HasMaxLength(3);
            modelBuilder.Entity<CheckoutDraft>().HasIndex(x => new { x.OrganizationId, x.StoreId, x.CashierId, x.CompletedOn });
            modelBuilder.Entity<CheckoutDraft>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.CheckoutDraftId);
            modelBuilder.Entity<CheckoutDraftLine>().HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
            modelBuilder.Entity<CheckoutDraftLine>().HasIndex(x => new { x.CheckoutDraftId, x.ProductId }).IsUnique();
            modelBuilder.Entity<CheckoutDraftLine>().Property(x => x.PriceSource).HasMaxLength(16).HasDefaultValue("catalog");
            modelBuilder.Entity<CheckoutDraftLine>().Property(x => x.PriceOverrideReason).HasMaxLength(200);
            modelBuilder.Entity<CheckoutDraftLine>().ToTable("CheckoutDraftLine", table => table.HasCheckConstraint("CK_CheckoutDraftLine_PriceSource",
                "[PriceSource] IN ('catalog','override') AND ([ServerPriceCents] IS NULL OR [ServerPriceCents] BETWEEN 0 AND 10000000000) AND ([PriceSource] = 'override' OR ([ServerPriceCents] IS NOT NULL AND [ServerPriceCents] = [UnitPriceCents]))"));
            modelBuilder.Entity<CheckoutDraft>().Property(x => x.PaymentStatus).HasMaxLength(32).HasDefaultValue("not-processed");
            modelBuilder.Entity<CheckoutDraft>().ToTable("CheckoutDraft", table => table.HasCheckConstraint("CK_CheckoutDraft_Payment",
                "[PaymentStatus] IN ('not-processed','recorded-externally') AND [ChangeDueCents] BETWEEN 0 AND 10000000000"));
            modelBuilder.Entity<CheckoutDraft>().HasMany(x => x.Tenders).WithOne().HasForeignKey(x => x.CheckoutDraftId);
            modelBuilder.Entity<CheckoutTender>().Property(x => x.Method).HasMaxLength(16);
            modelBuilder.Entity<CheckoutTender>().HasIndex(x => new { x.CheckoutDraftId, x.Sequence }).IsUnique();
            modelBuilder.Entity<CheckoutTender>().ToTable("CheckoutTender", table => table.HasCheckConstraint("CK_CheckoutTender_Values",
                "[Method] IN ('cash','card-external') AND [Sequence] BETWEEN 0 AND 9 AND [AmountCents] BETWEEN 1 AND 10000000000 AND [ChangeCents] >= 0 AND " +
                "(([Method] = 'cash' AND [CashReceivedCents] = [AmountCents] + [ChangeCents]) OR ([Method] = 'card-external' AND [CashReceivedCents] IS NULL AND [ChangeCents] = 0))"));
            modelBuilder.Entity<Product>().Property(x => x.Currency).HasMaxLength(3);
            modelBuilder.Entity<Product>().Property(x => x.Revision).IsConcurrencyToken().HasDefaultValue(1L);
            modelBuilder.Entity<Product>().ToTable("Product", table => table.HasCheckConstraint("CK_Product_AlphaPrice",
                "([PriceCents] IS NULL OR ([PriceCents] BETWEEN 0 AND 10000000000 AND [Currency] IS NOT NULL)) AND [Revision] > 0"));
            modelBuilder.Entity<StoreProductPrice>().HasOne<Location>().WithMany().HasForeignKey(x => new { x.StoreId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
            modelBuilder.Entity<StoreProductPrice>().HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
            modelBuilder.Entity<StoreProductPrice>().HasIndex(x => new { x.StoreId, x.ProductId }).IsUnique();
            modelBuilder.Entity<StoreProductPrice>().Property(x => x.Currency).HasMaxLength(3);
            modelBuilder.Entity<StoreProductPrice>().Property(x => x.Revision).IsConcurrencyToken();
            modelBuilder.Entity<StoreProductPrice>().ToTable("StoreProductPrice", table => table.HasCheckConstraint("CK_StoreProductPrice_Values",
                "([PriceCents] IS NULL OR [PriceCents] BETWEEN 0 AND 10000000000) AND [Revision] > 0"));
            modelBuilder.Entity<Category>().Property(x => x.Name).HasMaxLength(100);
            modelBuilder.Entity<Customer>().Property(x => x.Phone).HasMaxLength(20);
            modelBuilder.Entity<Location>().Property(x => x.Name).HasMaxLength(100);
            modelBuilder.Entity<Register>().Property(x => x.Name).HasMaxLength(100);
            modelBuilder.Entity<User>().Property(x => x.UserName).HasMaxLength(100);
            modelBuilder.Entity<User>().Property(x => x.NormalizedUserName).HasMaxLength(100);
            modelBuilder.Entity<OutboxMessage>().Property(x => x.Type).HasMaxLength(180);
            modelBuilder.Entity<Sale>().Property(x => x.ReceiptNumber).HasMaxLength(100);
            modelBuilder.Entity<Location>().HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            modelBuilder.Entity<Location>().HasIndex(x => new { x.OrganizationId, x.Name }).IsUnique();
            modelBuilder.Entity<Register>().HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId);
            modelBuilder.Entity<Register>().HasIndex(x => new { x.LocationId, x.Name }).IsUnique();
            modelBuilder.Entity<User>().HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            modelBuilder.Entity<User>().HasIndex(x => x.NormalizedUserName).IsUnique();
            modelBuilder.Entity<UserRegister>().HasKey(x => new { x.UserId, x.RegisterId });
            modelBuilder.Entity<User>().HasMany(x => x.Registers).WithOne().HasForeignKey(x => x.UserId);
            modelBuilder.Entity<UserRegister>().HasOne<Register>().WithMany().HasForeignKey(x => x.RegisterId);
            modelBuilder.Entity<User>().HasMany(x => x.Locations).WithOne().HasForeignKey(x => x.UserId);
            modelBuilder.Entity<UserLocation>().HasKey(x => new { x.UserId, x.LocationId });
            modelBuilder.Entity<UserLocation>().HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId);
            modelBuilder.Entity<Session>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
            modelBuilder.Entity<Session>().HasOne<Register>().WithMany().HasForeignKey(x => x.RegisterId);
            modelBuilder.Entity<Session>().Property(x => x.RefreshTokenHash).HasMaxLength(64);
            modelBuilder.Entity<Session>().HasIndex(x => x.RefreshTokenHash).IsUnique();
            modelBuilder.Entity<Category>().HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            modelBuilder.Entity<Category>().HasIndex(x => new { x.OrganizationId, x.Name }).IsUnique();
            modelBuilder.Entity<Product>().HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            modelBuilder.Entity<Product>().HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId);
            modelBuilder.Entity<Product>().HasOne<Product>().WithMany().HasForeignKey(x => x.ParentProductId);
            modelBuilder.Entity<Product>().HasOne<Product>().WithMany().HasForeignKey(x => x.MergedIntoId);
            modelBuilder.Entity<Product>().Property(x => x.Barcode).HasMaxLength(100);
            modelBuilder.Entity<Product>().Property(x => x.Sku).HasMaxLength(100);
            modelBuilder.Entity<Product>().HasIndex(x => new { x.OrganizationId, x.Barcode }).IsUnique().HasFilter("[Barcode] IS NOT NULL");
            modelBuilder.Entity<Product>().HasIndex(x => new { x.OrganizationId, x.Sku }).IsUnique();
            modelBuilder.Entity<StoreStock>().HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId);
            modelBuilder.Entity<StoreStock>().HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
            modelBuilder.Entity<StoreStock>().HasIndex(x => new { x.LocationId, x.ProductId }).IsUnique();
            modelBuilder.Entity<Customer>().HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            modelBuilder.Entity<Customer>().HasIndex(x => new { x.OrganizationId, x.Phone });
            modelBuilder.Entity<Shift>().HasOne<Register>().WithMany().HasForeignKey(x => x.RegisterId);
            modelBuilder.Entity<Shift>().HasOne<User>().WithMany().HasForeignKey(x => x.CashierId);
            modelBuilder.Entity<Shift>().HasIndex(x => x.RegisterId).IsUnique().HasFilter("[ClosedOn] IS NULL");
            modelBuilder.Entity<Shift>().HasIndex(x => x.CashierId).IsUnique().HasFilter("[ClosedOn] IS NULL");
            modelBuilder.Entity<Cart>().HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId);
            modelBuilder.Entity<Cart>().HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId);
            modelBuilder.Entity<Cart>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.CartId);
            modelBuilder.Entity<CartLine>().HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
            modelBuilder.Entity<CartLine>().HasIndex(x => new { x.CartId, x.ProductId }).IsUnique();
            modelBuilder.Entity<Sale>().HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            modelBuilder.Entity<Sale>().HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId);
            modelBuilder.Entity<Sale>().HasOne<Register>().WithMany().HasForeignKey(x => x.RegisterId);
            modelBuilder.Entity<Sale>().HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId);
            modelBuilder.Entity<Sale>().HasOne<Cart>().WithMany().HasForeignKey(x => x.CartId);
            modelBuilder.Entity<Sale>().HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId);
            modelBuilder.Entity<Sale>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.SaleId);
            modelBuilder.Entity<Sale>().HasMany(x => x.Payments).WithOne().HasForeignKey(x => x.SaleId);
            modelBuilder.Entity<Sale>().HasIndex(x => x.CartId).IsUnique();
            modelBuilder.Entity<Sale>().HasIndex(x => x.ReceiptNumber).IsUnique().HasFilter("[ReceiptNumber] IS NOT NULL");
            modelBuilder.Entity<Sale>().HasIndex(x => new { x.OrganizationId, x.LocationId, x.BusinessDate });
            modelBuilder.Entity<SaleLine>().HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
            modelBuilder.Entity<SaleLine>().HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId);
            modelBuilder.Entity<Refund>().HasOne<Sale>().WithMany().HasForeignKey(x => x.SaleId);
            modelBuilder.Entity<Refund>().HasOne<Shift>().WithMany().HasForeignKey(x => x.ShiftId);
            modelBuilder.Entity<Refund>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.RefundId);
            modelBuilder.Entity<RefundLine>().HasOne<SaleLine>().WithMany().HasForeignKey(x => x.SaleLineId);
            modelBuilder.Entity<AuditEvent>().HasIndex(x => new { x.OrganizationId, x.LocationId, x.CreatedOn });
            modelBuilder.Entity<Operation>().Property(x => x.Key).HasMaxLength(180);
            modelBuilder.Entity<Operation>().Property(x => x.ResponseJson).HasColumnType("nvarchar(max)");
            modelBuilder.Entity<Operation>().HasIndex(x => new { x.OrganizationId, x.ActorId, x.Key }).IsUnique();
            modelBuilder.Entity<OutboxMessage>().Property(x => x.Payload).HasColumnType("nvarchar(max)");
            modelBuilder.Entity<OutboxMessage>().HasIndex(x => new { x.Type, x.AggregateId }).IsUnique();
            modelBuilder.Entity<DayClose>().HasOne<Location>().WithMany().HasForeignKey(x => x.LocationId);
            modelBuilder.Entity<DayClose>().HasIndex(x => new { x.LocationId, x.BusinessDate }).IsUnique();
            ConfigureDiscounts(modelBuilder);
            ConfigureOperations(modelBuilder);
            ConfigureLoyalty(modelBuilder);
            foreach (var fk in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
                fk.DeleteBehavior = DeleteBehavior.Restrict;
            ConfigureLoyaltyCascades(modelBuilder);
            modelBuilder.Entity<CheckoutDraft>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.CheckoutDraftId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<Cart>().HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.CartId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<User>().HasMany(x => x.Locations).WithOne().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<User>().HasMany(x => x.Registers).WithOne().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        }

        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (ChangeTracker.Entries<Entity>().Any(e => (e.Entity is DiscountConfigurationVersion or DiscountExclusionPolicyVersion or DiscountConfiguration or DiscountExclusionPolicy) &&
                (e.State == EntityState.Deleted || (e.State == EntityState.Modified && e.Entity is DiscountConfigurationVersion or DiscountExclusionPolicyVersion))))
                throw new InvalidOperationException("Discount history is immutable; configurations and policies cannot be hard-deleted.");
            foreach (var entry in ChangeTracker.Entries<CheckoutDraft>().Where(e => e.State is EntityState.Modified or EntityState.Deleted))
                if (entry.OriginalValues.GetValue<DateTime?>(nameof(CheckoutDraft.CompletedOn)).HasValue)
                    throw new InvalidOperationException("Completed local sales are immutable.");
            foreach (var entry in ChangeTracker.Entries<CashShift>().Where(e => e.State is EntityState.Modified or EntityState.Deleted))
                if (entry.State == EntityState.Deleted || entry.OriginalValues.GetValue<DateTime?>(nameof(CashShift.ClosedOn)).HasValue)
                    throw new InvalidOperationException("Closed cash shifts are immutable.");
            if (ChangeTracker.Entries<Entity>().Any(e => e.State == EntityState.Deleted && e.Entity is StockMovement or CashMovement or StoreDayClose or StoreDayCloseTotal or AlphaRefund or AlphaRefundLine))
                throw new InvalidOperationException("Cash movements and day closes are immutable.");
            foreach (var entry in ChangeTracker.Entries<CheckoutTender>().Where(e => e.State is EntityState.Added or EntityState.Deleted))
            {
                // Tenders are written only alongside the completion that records them, and never removed.
                var parent = ChangeTracker.Entries<CheckoutDraft>().SingleOrDefault(x => x.Entity.Id == entry.Entity.CheckoutDraftId);
                if (entry.State == EntityState.Deleted || parent == null || parent.OriginalValues.GetValue<DateTime?>(nameof(CheckoutDraft.CompletedOn)).HasValue)
                    throw new InvalidOperationException("Recorded tenders are immutable.");
            }
            foreach (var entry in ChangeTracker.Entries<Entity>().Where(e => e.Entity is CheckoutDraftLine or CheckoutDraftDiscount && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                var draftId = entry.Entity is CheckoutDraftLine line ? line.CheckoutDraftId : ((CheckoutDraftDiscount)entry.Entity).CheckoutDraftId;
                var parent = ChangeTracker.Entries<CheckoutDraft>().SingleOrDefault(x => x.Entity.Id == draftId);
                if (parent == null || parent.OriginalValues.GetValue<DateTime?>(nameof(CheckoutDraft.CompletedOn)).HasValue)
                    throw new InvalidOperationException("Load the unfinished draft before modifying its lines.");
            }
            foreach (var entry in ChangeTracker.Entries<Product>().Where(e => e.State is EntityState.Added or EntityState.Modified).ToArray())
            {
                entry.Entity.NormalizedName = UnifiedPOS.Application.Services.AlphaService.NormalizeName(entry.Entity.Name);
                await SynchronizeLegacyPriceAsync(entry, cancellationToken);
            }
            foreach (var entry in ChangeTracker.Entries<Entity>().Where(e => e.State == EntityState.Modified))
            {
                if (entry.Entity is AlphaRefund or AlphaRefundLine or StockMovement or CashMovement or StoreDayClose or StoreDayCloseTotal or CheckoutTender or CheckoutQuote or AuditEvent or OutboxMessage or Operation or Payment or Refund or RefundLine or DayClose)
                    throw new InvalidOperationException("Immutable records cannot be modified.");
                entry.Entity.ModifiedOn = DateTime.UtcNow;
            }
            return await base.SaveChangesAsync(cancellationToken);
        }

        // Every supported currency has two minor digits, so the legacy decimal price and alpha minor units
        // stay one value. Legacy edits also advance the alpha revision so stale alpha writers get 409.
        private const decimal MinorUnitsPerMajorUnit = 100m;

        private async Task SynchronizeLegacyPriceAsync(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<Product> entry, CancellationToken ct)
        {
            var product = entry.Entity;
            var alphaPriceWritten = entry.State == EntityState.Added ? product.PriceCents.HasValue : entry.Property(x => x.PriceCents).IsModified;
            var legacyPriceWritten = entry.State == EntityState.Added ? product.Price != 0 : entry.Property(x => x.Price).IsModified;
            if (alphaPriceWritten) product.Price = (product.PriceCents ?? 0) / MinorUnitsPerMajorUnit;
            else if (legacyPriceWritten)
            {
                product.PriceCents = (long)Math.Round(product.Price * MinorUnitsPerMajorUnit, MidpointRounding.AwayFromZero);
                product.Currency ??= await Set<Organization>().AsNoTracking().Where(x => x.Id == product.OrganizationId).Select(x => x.Currency).SingleOrDefaultAsync(ct);
            }
            if (entry.State == EntityState.Modified && !entry.Property(x => x.Revision).IsModified) product.Revision++;
        }
    }
}

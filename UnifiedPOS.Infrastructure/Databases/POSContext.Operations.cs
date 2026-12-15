using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Domain.Entities;

namespace UnifiedPOS.Infrastructure.Databases;

public partial class POSContext
{
    private const string MaximumMinor = "10000000000";

    private static void ConfigureOperations(ModelBuilder modelBuilder)
    {
        var shift = modelBuilder.Entity<CashShift>();
        shift.HasOne<Location>().WithMany().HasForeignKey(x => new { x.StoreId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
        shift.HasOne<Register>().WithMany().HasForeignKey(x => new { x.RegisterId, x.StoreId }).HasPrincipalKey(x => new { x.Id, x.LocationId });
        shift.HasOne<User>().WithMany().HasForeignKey(x => x.OpenedBy);
        // At most one open drawer per register; the filtered index is the race-safe guard.
        shift.HasIndex(x => x.RegisterId).IsUnique().HasFilter("[ClosedOn] IS NULL").HasDatabaseName("IX_CashShift_OpenRegister");
        shift.HasIndex(x => new { x.StoreId, x.CreatedOn });
        shift.Property(x => x.Currency).HasMaxLength(3);
        shift.Property(x => x.OpenedByName).HasMaxLength(100);
        shift.Property(x => x.ClosedByName).HasMaxLength(100);
        shift.Property(x => x.CloseNote).HasMaxLength(500);
        shift.Property(x => x.Revision).IsConcurrencyToken();
        shift.ToTable("CashShift", t => t.HasCheckConstraint("CK_CashShift_Values",
            $"[Revision] > 0 AND [OpeningFloatCents] BETWEEN 0 AND {MaximumMinor} AND [PayInsCents] >= 0 AND [PayOutsCents] >= 0 AND [DropsCents] >= 0 AND " +
            "(([ClosedOn] IS NULL AND [ClosedBy] IS NULL AND [CountedCashCents] IS NULL AND [ExpectedCashCents] IS NULL AND [VarianceCents] IS NULL) OR " +
            "([ClosedOn] IS NOT NULL AND [ClosedBy] IS NOT NULL AND [CountedCashCents] >= 0 AND [ExpectedCashCents] IS NOT NULL AND [VarianceCents] = [CountedCashCents] - [ExpectedCashCents]))"));

        var movement = modelBuilder.Entity<CashMovement>();
        movement.HasOne<CashShift>().WithMany().HasForeignKey(x => x.ShiftId);
        movement.HasIndex(x => new { x.ShiftId, x.CreatedOn });
        movement.Property(x => x.Type).HasMaxLength(16);
        movement.Property(x => x.Reason).HasMaxLength(200);
        movement.Property(x => x.ActorName).HasMaxLength(100);
        movement.ToTable("CashMovement", t => t.HasCheckConstraint("CK_CashMovement_Values",
            $"[Type] IN ('pay-in','pay-out','drop') AND [AmountCents] BETWEEN 1 AND {MaximumMinor} AND LEN([Reason]) > 0"));

        var dayClose = modelBuilder.Entity<StoreDayClose>();
        dayClose.HasOne<Location>().WithMany().HasForeignKey(x => new { x.StoreId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
        dayClose.HasIndex(x => new { x.StoreId, x.BusinessDate }).IsUnique();
        dayClose.HasMany(x => x.Totals).WithOne().HasForeignKey(x => x.DayCloseId);
        dayClose.Property(x => x.TimeZoneId).HasMaxLength(100);
        dayClose.Property(x => x.ClosedByName).HasMaxLength(100);
        dayClose.Property(x => x.Note).HasMaxLength(500);
        var dayTotal = modelBuilder.Entity<StoreDayCloseTotal>();
        dayTotal.HasIndex(x => new { x.DayCloseId, x.Currency }).IsUnique();
        dayTotal.Property(x => x.Currency).HasMaxLength(3);
        dayTotal.ToTable("StoreDayCloseTotal", t => t.HasCheckConstraint("CK_StoreDayCloseTotal_Values",
            "[SalesCount] >= 0 AND [TotalCents] >= 0 AND [TaxCents] >= 0 AND [CashCents] >= 0 AND [CardCents] >= 0"));

        var counter = modelBuilder.Entity<StoreReceiptCounter>();
        counter.HasOne<Location>().WithMany().HasForeignKey(x => x.StoreId);
        counter.HasIndex(x => x.StoreId).IsUnique();
        counter.ToTable("StoreReceiptCounter", t => t.HasCheckConstraint("CK_StoreReceiptCounter_Values", "[LastNumber] >= 0"));

        modelBuilder.Entity<CheckoutDraft>().HasOne<CashShift>().WithMany().HasForeignKey(x => x.ShiftId);
        modelBuilder.Entity<CheckoutDraft>().HasIndex(x => x.ShiftId);
        modelBuilder.Entity<CheckoutDraft>().HasIndex(x => new { x.StoreId, x.ReceiptNumber }).IsUnique().HasFilter("[ReceiptNumber] IS NOT NULL");
        modelBuilder.Entity<CheckoutDraft>().HasIndex(x => new { x.OrganizationId, x.CompletedOn });
        var stockMovement = modelBuilder.Entity<StockMovement>();
        stockMovement.HasOne<Location>().WithMany().HasForeignKey(x => new { x.StoreId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId });
        stockMovement.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
        stockMovement.HasOne<CheckoutDraft>().WithMany().HasForeignKey(x => x.DraftId);
        stockMovement.HasIndex(x => new { x.StoreId, x.ProductId, x.CreatedOn });
        stockMovement.Property(x => x.Reason).HasMaxLength(16);
        stockMovement.Property(x => x.Note).HasMaxLength(500);
        stockMovement.ToTable("StockMovement", t => t.HasCheckConstraint("CK_StockMovement_Values",
            "[QuantityDelta] <> 0 AND [Reason] IN ('received','damaged','count','other','sale','refund','void') AND (([Reason] = 'sale' AND [DraftId] IS NOT NULL AND [QuantityDelta] < 0) OR ([Reason] IN ('refund','void') AND [DraftId] IS NOT NULL AND [QuantityDelta] > 0) OR ([Reason] NOT IN ('sale','refund','void') AND [DraftId] IS NULL))"));
        modelBuilder.Entity<StoreStock>().ToTable("StoreStock", t => t.HasCheckConstraint("CK_StoreStock_ReorderLevel", "[ReorderLevel] BETWEEN 0 AND 1000000"));

        modelBuilder.Entity<Register>().Property(x => x.ReceiptPrinter).HasMaxLength(100);
        modelBuilder.Entity<Register>().Property(x => x.Scanner).HasMaxLength(100);
        modelBuilder.Entity<Register>().Property(x => x.CardTerminalLabel).HasMaxLength(100);
        modelBuilder.Entity<Location>().Property(x => x.Latitude).HasPrecision(9, 6);
        modelBuilder.Entity<Location>().Property(x => x.Longitude).HasPrecision(9, 6);
        modelBuilder.Entity<Location>().ToTable("Location", t => t.HasCheckConstraint("CK_Location_Coordinates",
            "([Latitude] IS NULL AND [Longitude] IS NULL) OR ([Latitude] BETWEEN -90 AND 90 AND [Longitude] BETWEEN -180 AND 180)"));
        var customer = modelBuilder.Entity<Customer>();
        customer.Property(x => x.Name).HasMaxLength(160);
        customer.Property(x => x.Email).HasMaxLength(254);
        customer.Property(x => x.Notes).HasMaxLength(1000);
        customer.Property(x => x.Revision).IsConcurrencyToken().HasDefaultValue(1L);
        customer.ToTable("Customer", t => t.HasCheckConstraint("CK_Customer_Revision", "[Revision] > 0"));
        modelBuilder.Entity<CheckoutDraft>().HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId);
        modelBuilder.Entity<CheckoutDraft>().ToTable(t => t.HasCheckConstraint("CK_CheckoutDraft_Discount", "[DiscountCents] >= 0"));
        modelBuilder.Entity<Product>().ToTable(t => t.HasCheckConstraint("CK_Product_Cost", "[CostCents] IS NULL OR [CostCents] BETWEEN 0 AND 10000000000"));
        modelBuilder.Entity<CheckoutDraftLine>().ToTable(t => t.HasCheckConstraint("CK_CheckoutDraftLine_Cost", "[UnitCostCents] IS NULL OR [UnitCostCents] >= 0"));
        modelBuilder.Entity<CheckoutDraft>().ToTable(t => t.HasCheckConstraint("CK_CheckoutDraft_Reporting", "[CostCents] >= 0 AND [UncostedLineCount] >= 0 AND [LineCount] >= [UncostedLineCount] AND ([CheckoutSeconds] IS NULL OR [CheckoutSeconds] >= 0)"));
        modelBuilder.Entity<CheckoutDraft>().HasIndex(x => new { x.OrganizationId, x.CompletedOn });

        var refund = modelBuilder.Entity<AlphaRefund>();
        refund.HasOne<CheckoutDraft>().WithMany().HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Restrict);
        refund.HasOne<Location>().WithMany().HasForeignKey(x => new { x.StoreId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId }).OnDelete(DeleteBehavior.Restrict);
        refund.HasOne<CashShift>().WithMany().HasForeignKey(x => x.ShiftId).OnDelete(DeleteBehavior.Restrict);
        refund.Property(x => x.Kind).HasMaxLength(8);
        refund.Property(x => x.Currency).HasMaxLength(3);
        refund.Property(x => x.Method).HasMaxLength(16);
        refund.Property(x => x.Reason).HasMaxLength(200);
        refund.HasIndex(x => x.SaleId);
        refund.HasIndex(x => new { x.OrganizationId, x.CreatedOn });
        refund.ToTable("AlphaRefund", t => t.HasCheckConstraint("CK_AlphaRefund_Values", "[Kind] IN ('refund','void') AND [Method] IN ('cash','card-external') AND [AmountCents] > 0 AND [TaxCents] BETWEEN 0 AND [AmountCents] AND [ReceiptNumber] > 0"));
        var refundLine = modelBuilder.Entity<AlphaRefundLine>();
        refundLine.HasOne<AlphaRefund>().WithMany(x => x.Lines).HasForeignKey(x => x.RefundId).OnDelete(DeleteBehavior.Restrict);
        refundLine.HasOne<CheckoutDraftLine>().WithMany().HasForeignKey(x => x.SaleLineId).OnDelete(DeleteBehavior.Restrict);
        refundLine.Property(x => x.Name).HasMaxLength(160);
        refundLine.Property(x => x.Sku).HasMaxLength(64);
        refundLine.HasIndex(x => x.SaleLineId);
        refundLine.ToTable("AlphaRefundLine", t => t.HasCheckConstraint("CK_AlphaRefundLine_Values", "[Quantity] > 0 AND [AmountCents] >= 0"));

        var online = modelBuilder.Entity<RegisterOnlineInterval>();
        // Heartbeat history is operational telemetry and goes with its register.
        online.HasOne<Register>().WithMany().HasForeignKey(x => x.RegisterId).OnDelete(DeleteBehavior.Cascade);
        online.HasIndex(x => new { x.RegisterId, x.LastSeenOn });
        online.HasIndex(x => new { x.StoreId, x.LastSeenOn });
        online.ToTable("RegisterOnlineInterval", t => t.HasCheckConstraint("CK_RegisterOnlineInterval_Range", "[LastSeenOn] >= [StartedOn]"));

        var target = modelBuilder.Entity<RevenueTarget>();
        target.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        target.HasOne<Location>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
        target.Property(x => x.Period).HasMaxLength(5);
        target.Property(x => x.Currency).HasMaxLength(3);
        target.Property(x => x.Revision).IsConcurrencyToken();
        // One target per scope, period and currency; a filtered index keeps organization-wide targets unique too.
        target.HasIndex(x => new { x.OrganizationId, x.StoreId, x.Period, x.PeriodStart, x.Currency }).IsUnique().HasFilter("[StoreId] IS NOT NULL");
        target.HasIndex(x => new { x.OrganizationId, x.Period, x.PeriodStart, x.Currency }).IsUnique().HasFilter("[StoreId] IS NULL");
        target.ToTable("RevenueTarget", t => t.HasCheckConstraint("CK_RevenueTarget_Values", "[Period] IN ('month','year') AND [TargetCents] BETWEEN 1 AND 10000000000 AND [Revision] > 0"));

        var applied = modelBuilder.Entity<CheckoutDraftDiscount>();
        applied.HasOne<CheckoutDraft>().WithMany(x => x.Discounts).HasForeignKey(x => x.CheckoutDraftId);
        applied.HasOne<DiscountConfiguration>().WithMany().HasForeignKey(x => x.DiscountId).OnDelete(DeleteBehavior.Restrict);
        applied.HasOne<DiscountApproval>().WithMany().HasForeignKey(x => x.ApprovalId).OnDelete(DeleteBehavior.Restrict);
        applied.Property(x => x.Name).HasMaxLength(100);
        applied.Property(x => x.Source).HasMaxLength(16);
        applied.Property(x => x.Reason).HasMaxLength(200);
        applied.HasIndex(x => x.CheckoutDraftId);
        applied.ToTable("CheckoutDraftDiscount", t => t.HasCheckConstraint("CK_CheckoutDraftDiscount_Values", "[AmountCents] > 0 AND [Source] IN ('automatic','coupon','manual','cashier')"));
        var approval = modelBuilder.Entity<DiscountApproval>();
        approval.HasOne<Location>().WithMany().HasForeignKey(x => new { x.StoreId, x.OrganizationId }).HasPrincipalKey(x => new { x.Id, x.OrganizationId }).OnDelete(DeleteBehavior.Restrict);
        approval.HasOne<Register>().WithMany().HasForeignKey(x => new { x.RegisterId, x.StoreId }).HasPrincipalKey(x => new { x.Id, x.LocationId }).OnDelete(DeleteBehavior.Restrict);
        approval.HasOne<User>().WithMany().HasForeignKey(x => x.ApprovedBy).OnDelete(DeleteBehavior.Restrict);
        approval.Property(x => x.Reason).HasMaxLength(200);
        approval.HasIndex(x => new { x.DraftId, x.ExpiresOn });
        approval.ToTable("DiscountApproval", t => t.HasCheckConstraint("CK_DiscountApproval_Values", "[MaxBasisPoints] BETWEEN 1 AND 10000"));
        modelBuilder.Entity<Organization>().ToTable(t => t.HasCheckConstraint("CK_Organization_ManualDiscountLimit", "[CashierManualDiscountLimitBasisPoints] BETWEEN 0 AND 10000 AND [DiscountSettingsRevision] >= 0"));
        modelBuilder.Entity<CheckoutDraft>().Property(x => x.CustomerName).HasMaxLength(160);
        modelBuilder.Entity<Location>().Property(x => x.ReceiptFooter).HasMaxLength(500);
        modelBuilder.Entity<Location>().Property(x => x.ShowTaxBreakdown).HasDefaultValue(true);
    }
}

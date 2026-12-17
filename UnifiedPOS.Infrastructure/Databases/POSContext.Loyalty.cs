using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Infrastructure.Databases.Loyalty;
using LoyaltyTransaction = UnifiedPOS.Domain.Loyalty.Entities.Transaction;

namespace UnifiedPOS.Infrastructure.Databases;

public partial class POSContext
{
    private const string LoyaltyRowVersion = "RowVersion";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Loyalty enums are stored as the documented text values, never as numbers.
        StoreAsText<CustomerStatus>(configurationBuilder);
        StoreAsText<OtpPurpose>(configurationBuilder);
        StoreAsText<TransactionSource>(configurationBuilder);
        StoreAsText<TransactionStatus>(configurationBuilder);
        StoreAsText<PointLotSource>(configurationBuilder);
        StoreAsText<PointLotStatus>(configurationBuilder);
        StoreAsText<RaffleFrequency>(configurationBuilder);
        StoreAsText<RaffleStatus>(configurationBuilder);
        StoreAsText<PrizePayout>(configurationBuilder);
        StoreAsText<NotificationType>(configurationBuilder);
        StoreAsText<RefundExceptionStatus>(configurationBuilder);
        configurationBuilder.Properties<LedgerEntryType>()
            .HaveConversion<UpperEnumTextConverter<LedgerEntryType>>()
            .HaveMaxLength(EnumTextConverter<LedgerEntryType>.MaxLength)
            .AreUnicode(false);
    }

    private static void StoreAsText<TEnum>(ModelConfigurationBuilder configurationBuilder) where TEnum : struct, Enum =>
        configurationBuilder.Properties<TEnum>()
            .HaveConversion<EnumTextConverter<TEnum>>()
            .HaveMaxLength(EnumTextConverter<TEnum>.MaxLength)
            .AreUnicode(false);

    private static void ConfigureLoyalty(ModelBuilder model)
    {
        ConfigureLoyaltyMembers(model);
        ConfigureLoyaltyPoints(model);
        ConfigureLoyaltyTransactions(model);
        ConfigureLoyaltyProgram(model);
        ConfigureLoyaltyRaffles(model);
    }

    // Lines and promotion stores belong to their parent, unlike every other relation (restrict).
    private static void ConfigureLoyaltyCascades(ModelBuilder model)
    {
        model.Entity<LoyaltyTransaction>().HasMany(t => t.Lines).WithOne().HasForeignKey(l => l.TransactionId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<Promotion>().HasMany(p => p.Stores).WithOne().HasForeignKey(s => s.PromotionId).OnDelete(DeleteBehavior.Cascade);
    }

    private static void ConfigureLoyaltyMembers(ModelBuilder model)
    {
        var member = model.Entity<LoyaltyMember>();
        member.ToTable("LoyaltyMember", t => t.HasCheckConstraint(LoyaltyChecks.Name("LoyaltyMember", "Status"), LoyaltyChecks.In<CustomerStatus>("Status")));
        member.HasKey(m => m.CustomerId);
        member.Property(m => m.CustomerId).ValueGeneratedNever();
        member.Property(m => m.MemberCode).HasMaxLength(UnifiedPOS.Domain.Loyalty.MemberCode.Length).IsUnicode(false);
        member.Property(m => m.PhoneE164).HasMaxLength(16).IsUnicode(false);
        member.Property(m => m.Email).HasMaxLength(254).UseCollation(LoyaltyChecks.CaseInsensitiveCollation);
        member.Property(m => m.FirstName).HasMaxLength(100);
        member.Property(m => m.LastName).HasMaxLength(100);
        member.Property(m => m.PushToken).HasMaxLength(200);
        member.HasIndex(m => new { m.OrganizationId, m.MemberCode }).IsUnique();
        member.HasIndex(m => new { m.OrganizationId, m.PhoneE164 }).IsUnique();
        member.HasIndex(m => new { m.OrganizationId, m.Email }).IsUnique();
        member.HasOne<Customer>().WithOne().HasForeignKey<LoyaltyMember>(m => m.CustomerId);
        member.HasOne<Organization>().WithMany().HasForeignKey(m => m.OrganizationId);

        var profile = model.Entity<LoyaltyStoreProfile>();
        profile.ToTable("LoyaltyStoreProfile", t => t.HasCheckConstraint(LoyaltyChecks.Name("LoyaltyStoreProfile", "Radius"), "[GeofenceRadiusM] IS NULL OR [GeofenceRadiusM] > 0"));
        profile.HasKey(p => p.LocationId);
        profile.Property(p => p.LocationId).ValueGeneratedNever();
        profile.Property(p => p.Code).HasMaxLength(32).IsUnicode(false);
        profile.HasIndex(p => new { p.OrganizationId, p.Code }).IsUnique();
        profile.HasOne<Location>().WithOne().HasForeignKey<LoyaltyStoreProfile>(p => p.LocationId);
        profile.HasOne<Organization>().WithMany().HasForeignKey(p => p.OrganizationId);

        var otp = model.Entity<OtpChallenge>();
        otp.ToTable("LoyaltyOtpChallenge", t =>
        {
            t.HasCheckConstraint(LoyaltyChecks.Name("LoyaltyOtpChallenge", "Purpose"), LoyaltyChecks.In<OtpPurpose>("Purpose"));
            t.HasCheckConstraint(LoyaltyChecks.Name("LoyaltyOtpChallenge", "Attempts"), "[Attempts] >= 0");
            t.HasCheckConstraint(LoyaltyChecks.Name("LoyaltyOtpChallenge", "Payload"), LoyaltyChecks.IsJsonOrNull("Payload"));
        });
        otp.Property(o => o.PhoneE164).HasMaxLength(16).IsUnicode(false);
        otp.Property(o => o.CodeHash).HasMaxLength(128).IsUnicode(false);
        otp.HasIndex(o => new { o.OrganizationId, o.PhoneE164, o.Purpose, o.CreatedAt });
        otp.HasOne<Organization>().WithMany().HasForeignKey(o => o.OrganizationId);
    }

    private static void ConfigureLoyaltyPoints(ModelBuilder model)
    {
        var lot = model.Entity<PointLot>();
        const string lots = "LoyaltyPointLot";
        lot.ToTable(lots, t =>
        {
            t.HasCheckConstraint(LoyaltyChecks.Name(lots, "Source"), LoyaltyChecks.In<PointLotSource>("Source"));
            t.HasCheckConstraint(LoyaltyChecks.Name(lots, "Status"), LoyaltyChecks.In<PointLotStatus>("Status"));
            t.HasCheckConstraint(LoyaltyChecks.Name(lots, "Points"), "[PointsEarned] > 0 AND [PointsRemaining] >= 0 AND [PointsRemaining] <= [PointsEarned]");
            // Only active lots hold points; depleted and expired lots are empty.
            t.HasCheckConstraint(LoyaltyChecks.Name(lots, "StatusPoints"), "([Status] = 'active' AND [PointsRemaining] > 0) OR ([Status] <> 'active' AND [PointsRemaining] = 0)");
        });
        // Optimistic concurrency as a second line of defence behind the per-customer lock.
        lot.Property<byte[]>(LoyaltyRowVersion).IsRowVersion();
        lot.HasIndex(l => new { l.CustomerId, l.Status, l.ExpiresAt });
        lot.HasIndex(l => new { l.Status, l.ExpiresAt });
        lot.HasOne<LoyaltyMember>().WithMany().HasForeignKey(l => l.CustomerId);

        var ledger = model.Entity<LedgerEntry>();
        const string entries = "LoyaltyLedgerEntry";
        ledger.ToTable(entries, t =>
        {
            t.HasCheckConstraint(LoyaltyChecks.Name(entries, "EntryType"), LoyaltyChecks.In<LedgerEntryType>("EntryType", upperCase: true));
            t.HasCheckConstraint(LoyaltyChecks.Name(entries, "Points"), "[Points] <> 0");
        });
        ledger.Property(e => e.Reason).HasMaxLength(500);
        ledger.HasIndex(e => new { e.CustomerId, e.CreatedAt });
        ledger.HasIndex(e => e.LotId);
        ledger.HasIndex(e => e.TransactionId);
        ledger.HasOne<LoyaltyMember>().WithMany().HasForeignKey(e => e.CustomerId);
        ledger.HasOne<PointLot>().WithMany().HasForeignKey(e => e.LotId);
        ledger.HasOne<LoyaltyTransaction>().WithMany().HasForeignKey(e => e.TransactionId);
        ledger.HasOne<Raffle>().WithMany().HasForeignKey(e => e.RaffleId);
        ledger.HasOne<RefundException>().WithMany().HasForeignKey(e => e.RefundExceptionId);
        ledger.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedBy);

        var notification = model.Entity<Notification>();
        notification.ToTable("LoyaltyNotification", t =>
        {
            t.HasCheckConstraint(LoyaltyChecks.Name("LoyaltyNotification", "Type"), LoyaltyChecks.In<NotificationType>("Type"));
            t.HasCheckConstraint(LoyaltyChecks.Name("LoyaltyNotification", "Data"), LoyaltyChecks.IsJson("Data"));
        });
        notification.Property(n => n.Title).HasMaxLength(120);
        notification.Property(n => n.Body).HasMaxLength(500);
        notification.HasIndex(n => new { n.CustomerId, n.CreatedAt });
        notification.HasOne<LoyaltyMember>().WithMany().HasForeignKey(n => n.CustomerId);
    }

    private static void ConfigureLoyaltyTransactions(ModelBuilder model)
    {
        var sale = model.Entity<LoyaltyTransaction>();
        const string table = "LoyaltyTransaction";
        sale.ToTable(table, t =>
        {
            t.HasCheckConstraint(LoyaltyChecks.Name(table, "Source"), LoyaltyChecks.In<TransactionSource>("Source"));
            t.HasCheckConstraint(LoyaltyChecks.Name(table, "Status"), LoyaltyChecks.In<TransactionStatus>("Status"));
            t.HasCheckConstraint(LoyaltyChecks.Name(table, "Amounts"),
                "[GrossCents] >= 0 AND [DiscountCents] >= 0 AND [DiscountCents] <= [GrossCents] AND [TaxCents] >= 0"
                + " AND [PointsValueCents] >= 0 AND [NetPaidCents] >= 0 AND [EligibleCents] >= 0");
            t.HasCheckConstraint(LoyaltyChecks.Name(table, "Points"), "[PointsRedeemed] >= 0 AND [PointsEarned] >= 0");
            // Points need a member (BR-I03).
            t.HasCheckConstraint(LoyaltyChecks.Name(table, "MemberPoints"), "[CustomerId] IS NOT NULL OR ([PointsRedeemed] = 0 AND [PointsEarned] = 0)");
        });
        sale.Property(t => t.PosRef).HasMaxLength(64).IsUnicode(false);
        sale.Ignore(t => t.PayableBeforePointsCents);
        // Idempotency key (BR-E07): one sale per store and POS reference.
        sale.HasIndex(t => new { t.StoreId, t.PosRef }).IsUnique();
        sale.HasIndex(t => new { t.StoreId, t.OccurredAt });
        sale.HasIndex(t => t.CustomerId);
        sale.HasOne<Organization>().WithMany().HasForeignKey(t => t.OrganizationId);
        sale.HasOne<Location>().WithMany().HasForeignKey(t => t.StoreId);
        sale.HasOne<LoyaltyMember>().WithMany().HasForeignKey(t => t.CustomerId);
        sale.HasOne<User>().WithMany().HasForeignKey(t => t.CashierId);
        sale.HasOne<User>().WithMany().HasForeignKey(t => t.VoidedBy);

        var line = model.Entity<TransactionLine>();
        line.ToTable("LoyaltyTransactionLine", t =>
            t.HasCheckConstraint(LoyaltyChecks.Name("LoyaltyTransactionLine", "Amounts"), "[Qty] > 0 AND [UnitPriceCents] >= 0 AND [LineTotalCents] >= 0"));
        line.Property(l => l.Sku).HasMaxLength(32).IsUnicode(false);
        line.Property(l => l.Description).HasMaxLength(200);
        line.Property(l => l.Category).HasMaxLength(32).IsUnicode(false);
        line.Property(l => l.Qty).HasPrecision(9, 3);

        var refund = model.Entity<RefundException>();
        const string refunds = "LoyaltyRefundException";
        refund.ToTable(refunds, t =>
        {
            t.HasCheckConstraint(LoyaltyChecks.Name(refunds, "Status"), LoyaltyChecks.In<RefundExceptionStatus>("Status"));
            t.HasCheckConstraint(LoyaltyChecks.Name(refunds, "RefundCents"), "[RefundCents] > 0");
            t.HasCheckConstraint(LoyaltyChecks.Name(refunds, "Points"),
                "[SuggestedReversePoints] >= 0 AND [SuggestedRestorePoints] >= 0 AND [ShortfallPoints] >= 0"
                + " AND ([FinalReversePoints] IS NULL OR [FinalReversePoints] >= 0)"
                + " AND ([FinalRestorePoints] IS NULL OR [FinalRestorePoints] >= 0)");
        });
        refund.Property(r => r.Note).HasMaxLength(1000);
        refund.HasIndex(r => new { r.OrganizationId, r.Status });
        refund.HasIndex(r => r.TransactionId);
        refund.HasOne<Organization>().WithMany().HasForeignKey(r => r.OrganizationId);
        refund.HasOne<LoyaltyTransaction>().WithMany().HasForeignKey(r => r.TransactionId);
        refund.HasOne<User>().WithMany().HasForeignKey(r => r.LoggedBy);
        refund.HasOne<User>().WithMany().HasForeignKey(r => r.DecidedBy);
    }

    private static void ConfigureLoyaltyProgram(ModelBuilder model)
    {
        var setting = model.Entity<ProgramSetting>();
        setting.ToTable("LoyaltyProgramSetting", t => t.HasCheckConstraint(LoyaltyChecks.Name("LoyaltyProgramSetting", "Value"), LoyaltyChecks.IsJsonValue("Value")));
        setting.HasKey(s => new { s.OrganizationId, s.Key });
        setting.Property(s => s.Key).HasMaxLength(64).IsUnicode(false);
        setting.HasOne<Organization>().WithMany().HasForeignKey(s => s.OrganizationId);
        setting.HasOne<User>().WithMany().HasForeignKey(s => s.UpdatedBy);

        var promotion = model.Entity<Promotion>();
        promotion.ToTable("LoyaltyPromotion", t => t.HasCheckConstraint(LoyaltyChecks.Name("LoyaltyPromotion", "Dates"), "[EndsAt] > [StartsAt]"));
        promotion.Property(p => p.Title).HasMaxLength(120);
        promotion.Property(p => p.Description).HasMaxLength(1000);
        promotion.Property(p => p.ImageUrl).HasMaxLength(500);
        promotion.Property(p => p.ModisoftPromoRef).HasMaxLength(64);
        promotion.HasIndex(p => new { p.OrganizationId, p.Active, p.EndsAt });
        promotion.HasOne<Organization>().WithMany().HasForeignKey(p => p.OrganizationId);

        var promotionStore = model.Entity<PromotionStore>();
        promotionStore.ToTable("LoyaltyPromotionStore");
        promotionStore.HasKey(s => new { s.PromotionId, s.StoreId });
        promotionStore.HasIndex(s => s.StoreId);
        promotionStore.HasOne<Location>().WithMany().HasForeignKey(s => s.StoreId);
    }

    private static void ConfigureLoyaltyRaffles(ModelBuilder model)
    {
        var raffle = model.Entity<Raffle>();
        const string raffles = "LoyaltyRaffle";
        raffle.ToTable(raffles, t =>
        {
            t.HasCheckConstraint(LoyaltyChecks.Name(raffles, "Frequency"), LoyaltyChecks.In<RaffleFrequency>("Frequency"));
            t.HasCheckConstraint(LoyaltyChecks.Name(raffles, "Status"), LoyaltyChecks.In<RaffleStatus>("Status"));
            t.HasCheckConstraint(LoyaltyChecks.Name(raffles, "Period"), "[PeriodEnd] >= [PeriodStart]");
            t.HasCheckConstraint(LoyaltyChecks.Name(raffles, "Prize"), "[PrizeCents] > 0 AND [WinnersCount] > 0");
            t.HasCheckConstraint(LoyaltyChecks.Name(raffles, "PointsPerEntry"), "[PointsPerEntry] > 0");
        });
        raffle.Property(r => r.Seed).HasMaxLength(64).IsUnicode(false);
        // Periods never overlap, so one raffle per organization and start date (BR-F02).
        raffle.HasIndex(r => new { r.OrganizationId, r.PeriodStart }).IsUnique();
        raffle.HasIndex(r => r.Status);
        raffle.HasOne<Organization>().WithMany().HasForeignKey(r => r.OrganizationId);
        raffle.HasOne<User>().WithMany().HasForeignKey(r => r.DrawnBy);

        var contribution = model.Entity<RaffleContribution>();
        contribution.ToTable("LoyaltyRaffleContribution", t => t.HasCheckConstraint(LoyaltyChecks.Name("LoyaltyRaffleContribution", "ExpiredPoints"), "[ExpiredPoints] > 0"));
        // A lot expires once, so it contributes once (keeps the expiry job idempotent).
        contribution.HasIndex(c => c.LotId).IsUnique();
        contribution.HasIndex(c => new { c.RaffleId, c.CustomerId });
        contribution.HasOne<Raffle>().WithMany().HasForeignKey(c => c.RaffleId);
        contribution.HasOne<LoyaltyMember>().WithMany().HasForeignKey(c => c.CustomerId);
        contribution.HasOne<PointLot>().WithMany().HasForeignKey(c => c.LotId);

        var winner = model.Entity<RaffleWinner>();
        const string winners = "LoyaltyRaffleWinner";
        winner.ToTable(winners, t =>
        {
            t.HasCheckConstraint(LoyaltyChecks.Name(winners, "Payout"), LoyaltyChecks.In<PrizePayout>("Payout"));
            t.HasCheckConstraint(LoyaltyChecks.Name(winners, "Entries"), "[Entries] > 0 AND [PrizeCents] > 0");
            t.HasCheckConstraint(LoyaltyChecks.Name(winners, "Prize"), "([Payout] = 'points' AND [LotId] IS NOT NULL) OR ([Payout] = 'voucher' AND [VoucherCode] IS NOT NULL)");
        });
        winner.Property(w => w.VoucherCode).HasMaxLength(16).IsUnicode(false);
        // A customer can win at most once per draw (BR-F04).
        winner.HasIndex(w => new { w.RaffleId, w.CustomerId }).IsUnique();
        winner.HasOne<Raffle>().WithMany().HasForeignKey(w => w.RaffleId);
        winner.HasOne<LoyaltyMember>().WithMany().HasForeignKey(w => w.CustomerId);
        winner.HasOne<PointLot>().WithMany().HasForeignKey(w => w.LotId);
    }
}

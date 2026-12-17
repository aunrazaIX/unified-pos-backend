using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class LoyaltyProgram : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LoyaltyMember",
                columns: table => new
                {
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberCode = table.Column<string>(type: "varchar(11)", unicode: false, maxLength: 11, nullable: false),
                    PhoneE164 = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false, collation: "SQL_Latin1_General_CP1_CI_AS"),
                    FirstName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    LastName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PhoneVerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PushOptIn = table.Column<bool>(type: "bit", nullable: false),
                    LocationOptIn = table.Column<bool>(type: "bit", nullable: false),
                    PushToken = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyMember", x => x.CustomerId);
                    table.CheckConstraint("CK_LoyaltyMember_Status", "[Status] IN ('active', 'suspended')");
                    table.ForeignKey(
                        name: "FK_LoyaltyMember_Customer_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customer",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyMember_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyOtpChallenge",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PhoneE164 = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    Purpose = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CodeHash = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    Payload = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ConsumedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyOtpChallenge", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyOtpChallenge_Attempts", "[Attempts] >= 0");
                    table.CheckConstraint("CK_LoyaltyOtpChallenge_Payload", "[Payload] IS NULL OR ISJSON([Payload]) = 1");
                    table.CheckConstraint("CK_LoyaltyOtpChallenge_Purpose", "[Purpose] IN ('register', 'login')");
                    table.ForeignKey(
                        name: "FK_LoyaltyOtpChallenge_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyProgramSetting",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Value = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyProgramSetting", x => new { x.OrganizationId, x.Key });
                    table.CheckConstraint("CK_LoyaltyProgramSetting_Value", "ISJSON([Value], VALUE) = 1");
                    table.ForeignKey(
                        name: "FK_LoyaltyProgramSetting_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyProgramSetting_User_UpdatedBy",
                        column: x => x.UpdatedBy,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyPromotion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ImageUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ModisoftPromoRef = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    Active = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyPromotion", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyPromotion_Dates", "[EndsAt] > [StartsAt]");
                    table.ForeignKey(
                        name: "FK_LoyaltyPromotion_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyRaffle",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    Frequency = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    PrizeCents = table.Column<long>(type: "bigint", nullable: false),
                    WinnersCount = table.Column<int>(type: "int", nullable: false),
                    PointsPerEntry = table.Column<int>(type: "int", nullable: false),
                    Seed = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    DrawnAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DrawnBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyRaffle", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyRaffle_Frequency", "[Frequency] IN ('monthly', 'quarterly')");
                    table.CheckConstraint("CK_LoyaltyRaffle_Period", "[PeriodEnd] >= [PeriodStart]");
                    table.CheckConstraint("CK_LoyaltyRaffle_PointsPerEntry", "[PointsPerEntry] > 0");
                    table.CheckConstraint("CK_LoyaltyRaffle_Prize", "[PrizeCents] > 0 AND [WinnersCount] > 0");
                    table.CheckConstraint("CK_LoyaltyRaffle_Status", "[Status] IN ('open', 'closed', 'drawn')");
                    table.ForeignKey(
                        name: "FK_LoyaltyRaffle_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyRaffle_User_DrawnBy",
                        column: x => x.DrawnBy,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyStoreProfile",
                columns: table => new
                {
                    LocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    GeofenceRadiusM = table.Column<int>(type: "int", nullable: true),
                    IsPilot = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyStoreProfile", x => x.LocationId);
                    table.CheckConstraint("CK_LoyaltyStoreProfile_Radius", "[GeofenceRadiusM] IS NULL OR [GeofenceRadiusM] > 0");
                    table.ForeignKey(
                        name: "FK_LoyaltyStoreProfile_Location_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Location",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyStoreProfile_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyNotification",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Data = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PushedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReadAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyNotification", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyNotification_Data", "ISJSON([Data]) = 1");
                    table.CheckConstraint("CK_LoyaltyNotification_Type", "[Type] IN ('points_earned', 'points_redeemed', 'expiry_reminder', 'points_expired', 'promo', 'raffle_win')");
                    table.ForeignKey(
                        name: "FK_LoyaltyNotification_LoyaltyMember_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "LoyaltyMember",
                        principalColumn: "CustomerId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyPointLot",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Source = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    SourceRef = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PointsEarned = table.Column<int>(type: "int", nullable: false),
                    PointsRemaining = table.Column<int>(type: "int", nullable: false),
                    EarnedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Status = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    RemindedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyPointLot", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyPointLot_Points", "[PointsEarned] > 0 AND [PointsRemaining] >= 0 AND [PointsRemaining] <= [PointsEarned]");
                    table.CheckConstraint("CK_LoyaltyPointLot_Source", "[Source] IN ('earn', 'adjust', 'raffle_prize', 'restore')");
                    table.CheckConstraint("CK_LoyaltyPointLot_Status", "[Status] IN ('active', 'depleted', 'expired')");
                    table.CheckConstraint("CK_LoyaltyPointLot_StatusPoints", "([Status] = 'active' AND [PointsRemaining] > 0) OR ([Status] <> 'active' AND [PointsRemaining] = 0)");
                    table.ForeignKey(
                        name: "FK_LoyaltyPointLot_LoyaltyMember_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "LoyaltyMember",
                        principalColumn: "CustomerId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyTransaction",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PosRef = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Source = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    GrossCents = table.Column<long>(type: "bigint", nullable: false),
                    DiscountCents = table.Column<long>(type: "bigint", nullable: false),
                    TaxCents = table.Column<long>(type: "bigint", nullable: false),
                    PointsRedeemed = table.Column<int>(type: "int", nullable: false),
                    PointsValueCents = table.Column<long>(type: "bigint", nullable: false),
                    NetPaidCents = table.Column<long>(type: "bigint", nullable: false),
                    EligibleCents = table.Column<long>(type: "bigint", nullable: false),
                    PointsEarned = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CashierId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VoidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VoidedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyTransaction", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyTransaction_Amounts", "[GrossCents] >= 0 AND [DiscountCents] >= 0 AND [DiscountCents] <= [GrossCents] AND [TaxCents] >= 0 AND [PointsValueCents] >= 0 AND [NetPaidCents] >= 0 AND [EligibleCents] >= 0");
                    table.CheckConstraint("CK_LoyaltyTransaction_MemberPoints", "[CustomerId] IS NOT NULL OR ([PointsRedeemed] = 0 AND [PointsEarned] = 0)");
                    table.CheckConstraint("CK_LoyaltyTransaction_Points", "[PointsRedeemed] >= 0 AND [PointsEarned] >= 0");
                    table.CheckConstraint("CK_LoyaltyTransaction_Source", "[Source] IN ('simulator', 'batch', 'realtime')");
                    table.CheckConstraint("CK_LoyaltyTransaction_Status", "[Status] IN ('completed', 'voided')");
                    table.ForeignKey(
                        name: "FK_LoyaltyTransaction_Location_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Location",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyTransaction_LoyaltyMember_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "LoyaltyMember",
                        principalColumn: "CustomerId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyTransaction_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyTransaction_User_CashierId",
                        column: x => x.CashierId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyTransaction_User_VoidedBy",
                        column: x => x.VoidedBy,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyPromotionStore",
                columns: table => new
                {
                    PromotionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyPromotionStore", x => new { x.PromotionId, x.StoreId });
                    table.ForeignKey(
                        name: "FK_LoyaltyPromotionStore_Location_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Location",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyPromotionStore_LoyaltyPromotion_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "LoyaltyPromotion",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyRaffleContribution",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RaffleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExpiredPoints = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyRaffleContribution", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyRaffleContribution_ExpiredPoints", "[ExpiredPoints] > 0");
                    table.ForeignKey(
                        name: "FK_LoyaltyRaffleContribution_LoyaltyMember_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "LoyaltyMember",
                        principalColumn: "CustomerId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyRaffleContribution_LoyaltyPointLot_LotId",
                        column: x => x.LotId,
                        principalTable: "LoyaltyPointLot",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyRaffleContribution_LoyaltyRaffle_RaffleId",
                        column: x => x.RaffleId,
                        principalTable: "LoyaltyRaffle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyRaffleWinner",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RaffleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Entries = table.Column<int>(type: "int", nullable: false),
                    PrizeCents = table.Column<long>(type: "bigint", nullable: false),
                    Payout = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    LotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VoucherCode = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyRaffleWinner", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyRaffleWinner_Entries", "[Entries] > 0 AND [PrizeCents] > 0");
                    table.CheckConstraint("CK_LoyaltyRaffleWinner_Payout", "[Payout] IN ('points', 'voucher')");
                    table.CheckConstraint("CK_LoyaltyRaffleWinner_Prize", "([Payout] = 'points' AND [LotId] IS NOT NULL) OR ([Payout] = 'voucher' AND [VoucherCode] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_LoyaltyRaffleWinner_LoyaltyMember_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "LoyaltyMember",
                        principalColumn: "CustomerId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyRaffleWinner_LoyaltyPointLot_LotId",
                        column: x => x.LotId,
                        principalTable: "LoyaltyPointLot",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyRaffleWinner_LoyaltyRaffle_RaffleId",
                        column: x => x.RaffleId,
                        principalTable: "LoyaltyRaffle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyRefundException",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TransactionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RefundCents = table.Column<long>(type: "bigint", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    SuggestedReversePoints = table.Column<int>(type: "int", nullable: false),
                    SuggestedRestorePoints = table.Column<int>(type: "int", nullable: false),
                    FinalReversePoints = table.Column<int>(type: "int", nullable: true),
                    FinalRestorePoints = table.Column<int>(type: "int", nullable: true),
                    ShortfallPoints = table.Column<int>(type: "int", nullable: false),
                    LoggedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LoggedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyRefundException", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyRefundException_Points", "[SuggestedReversePoints] >= 0 AND [SuggestedRestorePoints] >= 0 AND [ShortfallPoints] >= 0 AND ([FinalReversePoints] IS NULL OR [FinalReversePoints] >= 0) AND ([FinalRestorePoints] IS NULL OR [FinalRestorePoints] >= 0)");
                    table.CheckConstraint("CK_LoyaltyRefundException_RefundCents", "[RefundCents] > 0");
                    table.CheckConstraint("CK_LoyaltyRefundException_Status", "[Status] IN ('logged', 'approved', 'rejected')");
                    table.ForeignKey(
                        name: "FK_LoyaltyRefundException_LoyaltyTransaction_TransactionId",
                        column: x => x.TransactionId,
                        principalTable: "LoyaltyTransaction",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyRefundException_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyRefundException_User_DecidedBy",
                        column: x => x.DecidedBy,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyRefundException_User_LoggedBy",
                        column: x => x.LoggedBy,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyTransactionLine",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TransactionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sku = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Qty = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    UnitPriceCents = table.Column<long>(type: "bigint", nullable: false),
                    LineTotalCents = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyTransactionLine", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyTransactionLine_Amounts", "[Qty] > 0 AND [UnitPriceCents] >= 0 AND [LineTotalCents] >= 0");
                    table.ForeignKey(
                        name: "FK_LoyaltyTransactionLine_LoyaltyTransaction_TransactionId",
                        column: x => x.TransactionId,
                        principalTable: "LoyaltyTransaction",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyLedgerEntry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntryType = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Points = table.Column<int>(type: "int", nullable: false),
                    LotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TransactionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RaffleId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RefundExceptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyLedgerEntry", x => x.Id);
                    table.CheckConstraint("CK_LoyaltyLedgerEntry_EntryType", "[EntryType] IN ('EARN', 'REDEEM', 'EXPIRE', 'ADJUST', 'REVERSAL', 'RAFFLE_PRIZE')");
                    table.CheckConstraint("CK_LoyaltyLedgerEntry_Points", "[Points] <> 0");
                    table.ForeignKey(
                        name: "FK_LoyaltyLedgerEntry_LoyaltyMember_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "LoyaltyMember",
                        principalColumn: "CustomerId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyLedgerEntry_LoyaltyPointLot_LotId",
                        column: x => x.LotId,
                        principalTable: "LoyaltyPointLot",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyLedgerEntry_LoyaltyRaffle_RaffleId",
                        column: x => x.RaffleId,
                        principalTable: "LoyaltyRaffle",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyLedgerEntry_LoyaltyRefundException_RefundExceptionId",
                        column: x => x.RefundExceptionId,
                        principalTable: "LoyaltyRefundException",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyLedgerEntry_LoyaltyTransaction_TransactionId",
                        column: x => x.TransactionId,
                        principalTable: "LoyaltyTransaction",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyLedgerEntry_User_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyLedgerEntry_CreatedBy",
                table: "LoyaltyLedgerEntry",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyLedgerEntry_CustomerId_CreatedAt",
                table: "LoyaltyLedgerEntry",
                columns: new[] { "CustomerId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyLedgerEntry_LotId",
                table: "LoyaltyLedgerEntry",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyLedgerEntry_RaffleId",
                table: "LoyaltyLedgerEntry",
                column: "RaffleId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyLedgerEntry_RefundExceptionId",
                table: "LoyaltyLedgerEntry",
                column: "RefundExceptionId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyLedgerEntry_TransactionId",
                table: "LoyaltyLedgerEntry",
                column: "TransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyMember_OrganizationId_Email",
                table: "LoyaltyMember",
                columns: new[] { "OrganizationId", "Email" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyMember_OrganizationId_MemberCode",
                table: "LoyaltyMember",
                columns: new[] { "OrganizationId", "MemberCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyMember_OrganizationId_PhoneE164",
                table: "LoyaltyMember",
                columns: new[] { "OrganizationId", "PhoneE164" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyNotification_CustomerId_CreatedAt",
                table: "LoyaltyNotification",
                columns: new[] { "CustomerId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyOtpChallenge_OrganizationId_PhoneE164_Purpose_CreatedAt",
                table: "LoyaltyOtpChallenge",
                columns: new[] { "OrganizationId", "PhoneE164", "Purpose", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyPointLot_CustomerId_Status_ExpiresAt",
                table: "LoyaltyPointLot",
                columns: new[] { "CustomerId", "Status", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyPointLot_Status_ExpiresAt",
                table: "LoyaltyPointLot",
                columns: new[] { "Status", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyProgramSetting_UpdatedBy",
                table: "LoyaltyProgramSetting",
                column: "UpdatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyPromotion_OrganizationId_Active_EndsAt",
                table: "LoyaltyPromotion",
                columns: new[] { "OrganizationId", "Active", "EndsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyPromotionStore_StoreId",
                table: "LoyaltyPromotionStore",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRaffle_DrawnBy",
                table: "LoyaltyRaffle",
                column: "DrawnBy");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRaffle_OrganizationId_PeriodStart",
                table: "LoyaltyRaffle",
                columns: new[] { "OrganizationId", "PeriodStart" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRaffle_Status",
                table: "LoyaltyRaffle",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRaffleContribution_CustomerId",
                table: "LoyaltyRaffleContribution",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRaffleContribution_LotId",
                table: "LoyaltyRaffleContribution",
                column: "LotId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRaffleContribution_RaffleId_CustomerId",
                table: "LoyaltyRaffleContribution",
                columns: new[] { "RaffleId", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRaffleWinner_CustomerId",
                table: "LoyaltyRaffleWinner",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRaffleWinner_LotId",
                table: "LoyaltyRaffleWinner",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRaffleWinner_RaffleId_CustomerId",
                table: "LoyaltyRaffleWinner",
                columns: new[] { "RaffleId", "CustomerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRefundException_DecidedBy",
                table: "LoyaltyRefundException",
                column: "DecidedBy");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRefundException_LoggedBy",
                table: "LoyaltyRefundException",
                column: "LoggedBy");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRefundException_OrganizationId_Status",
                table: "LoyaltyRefundException",
                columns: new[] { "OrganizationId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRefundException_TransactionId",
                table: "LoyaltyRefundException",
                column: "TransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyStoreProfile_OrganizationId_Code",
                table: "LoyaltyStoreProfile",
                columns: new[] { "OrganizationId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyTransaction_CashierId",
                table: "LoyaltyTransaction",
                column: "CashierId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyTransaction_CustomerId",
                table: "LoyaltyTransaction",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyTransaction_OrganizationId",
                table: "LoyaltyTransaction",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyTransaction_StoreId_OccurredAt",
                table: "LoyaltyTransaction",
                columns: new[] { "StoreId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyTransaction_StoreId_PosRef",
                table: "LoyaltyTransaction",
                columns: new[] { "StoreId", "PosRef" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyTransaction_VoidedBy",
                table: "LoyaltyTransaction",
                column: "VoidedBy");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyTransactionLine_TransactionId",
                table: "LoyaltyTransactionLine",
                column: "TransactionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LoyaltyLedgerEntry");

            migrationBuilder.DropTable(
                name: "LoyaltyNotification");

            migrationBuilder.DropTable(
                name: "LoyaltyOtpChallenge");

            migrationBuilder.DropTable(
                name: "LoyaltyProgramSetting");

            migrationBuilder.DropTable(
                name: "LoyaltyPromotionStore");

            migrationBuilder.DropTable(
                name: "LoyaltyRaffleContribution");

            migrationBuilder.DropTable(
                name: "LoyaltyRaffleWinner");

            migrationBuilder.DropTable(
                name: "LoyaltyStoreProfile");

            migrationBuilder.DropTable(
                name: "LoyaltyTransactionLine");

            migrationBuilder.DropTable(
                name: "LoyaltyRefundException");

            migrationBuilder.DropTable(
                name: "LoyaltyPromotion");

            migrationBuilder.DropTable(
                name: "LoyaltyPointLot");

            migrationBuilder.DropTable(
                name: "LoyaltyRaffle");

            migrationBuilder.DropTable(
                name: "LoyaltyTransaction");

            migrationBuilder.DropTable(
                name: "LoyaltyMember");
        }
    }
}

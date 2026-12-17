BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyMember] (
        [CustomerId] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [MemberCode] varchar(11) NOT NULL,
        [PhoneE164] varchar(16) NOT NULL,
        [Email] nvarchar(254) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
        [FirstName] nvarchar(100) NULL,
        [LastName] nvarchar(100) NULL,
        [PhoneVerifiedAt] datetimeoffset NOT NULL,
        [PushOptIn] bit NOT NULL,
        [LocationOptIn] bit NOT NULL,
        [PushToken] nvarchar(200) NULL,
        [Status] varchar(32) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_LoyaltyMember] PRIMARY KEY ([CustomerId]),
        CONSTRAINT [CK_LoyaltyMember_Status] CHECK ([Status] IN ('active', 'suspended')),
        CONSTRAINT [FK_LoyaltyMember_Customer_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customer] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyMember_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyOtpChallenge] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [PhoneE164] varchar(16) NOT NULL,
        [Purpose] varchar(32) NOT NULL,
        [CodeHash] varchar(128) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [ExpiresAt] datetimeoffset NOT NULL,
        [Attempts] int NOT NULL,
        [Payload] nvarchar(max) NULL,
        [ConsumedAt] datetimeoffset NULL,
        CONSTRAINT [PK_LoyaltyOtpChallenge] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltyOtpChallenge_Attempts] CHECK ([Attempts] >= 0),
        CONSTRAINT [CK_LoyaltyOtpChallenge_Payload] CHECK ([Payload] IS NULL OR ISJSON([Payload]) = 1),
        CONSTRAINT [CK_LoyaltyOtpChallenge_Purpose] CHECK ([Purpose] IN ('register', 'login')),
        CONSTRAINT [FK_LoyaltyOtpChallenge_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyProgramSetting] (
        [OrganizationId] uniqueidentifier NOT NULL,
        [Key] varchar(64) NOT NULL,
        [Value] nvarchar(max) NOT NULL,
        [UpdatedBy] uniqueidentifier NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_LoyaltyProgramSetting] PRIMARY KEY ([OrganizationId], [Key]),
        CONSTRAINT [CK_LoyaltyProgramSetting_Value] CHECK (ISJSON([Value], VALUE) = 1),
        CONSTRAINT [FK_LoyaltyProgramSetting_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyProgramSetting_User_UpdatedBy] FOREIGN KEY ([UpdatedBy]) REFERENCES [User] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyPromotion] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [Title] nvarchar(120) NOT NULL,
        [Description] nvarchar(1000) NOT NULL,
        [ImageUrl] nvarchar(500) NULL,
        [ModisoftPromoRef] nvarchar(64) NULL,
        [StartsAt] datetimeoffset NOT NULL,
        [EndsAt] datetimeoffset NOT NULL,
        [Priority] int NOT NULL,
        [Active] bit NOT NULL,
        CONSTRAINT [PK_LoyaltyPromotion] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltyPromotion_Dates] CHECK ([EndsAt] > [StartsAt]),
        CONSTRAINT [FK_LoyaltyPromotion_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyRaffle] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [PeriodStart] date NOT NULL,
        [PeriodEnd] date NOT NULL,
        [Frequency] varchar(32) NOT NULL,
        [Status] varchar(32) NOT NULL,
        [PrizeCents] bigint NOT NULL,
        [WinnersCount] int NOT NULL,
        [PointsPerEntry] int NOT NULL,
        [Seed] varchar(64) NULL,
        [DrawnAt] datetimeoffset NULL,
        [DrawnBy] uniqueidentifier NULL,
        CONSTRAINT [PK_LoyaltyRaffle] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltyRaffle_Frequency] CHECK ([Frequency] IN ('monthly', 'quarterly')),
        CONSTRAINT [CK_LoyaltyRaffle_Period] CHECK ([PeriodEnd] >= [PeriodStart]),
        CONSTRAINT [CK_LoyaltyRaffle_PointsPerEntry] CHECK ([PointsPerEntry] > 0),
        CONSTRAINT [CK_LoyaltyRaffle_Prize] CHECK ([PrizeCents] > 0 AND [WinnersCount] > 0),
        CONSTRAINT [CK_LoyaltyRaffle_Status] CHECK ([Status] IN ('open', 'closed', 'drawn')),
        CONSTRAINT [FK_LoyaltyRaffle_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyRaffle_User_DrawnBy] FOREIGN KEY ([DrawnBy]) REFERENCES [User] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyStoreProfile] (
        [LocationId] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [Code] varchar(32) NOT NULL,
        [GeofenceRadiusM] int NULL,
        [IsPilot] bit NOT NULL,
        CONSTRAINT [PK_LoyaltyStoreProfile] PRIMARY KEY ([LocationId]),
        CONSTRAINT [CK_LoyaltyStoreProfile_Radius] CHECK ([GeofenceRadiusM] IS NULL OR [GeofenceRadiusM] > 0),
        CONSTRAINT [FK_LoyaltyStoreProfile_Location_LocationId] FOREIGN KEY ([LocationId]) REFERENCES [Location] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyStoreProfile_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyNotification] (
        [Id] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [Type] varchar(32) NOT NULL,
        [Title] nvarchar(120) NOT NULL,
        [Body] nvarchar(500) NOT NULL,
        [Data] nvarchar(max) NOT NULL,
        [PushedAt] datetimeoffset NULL,
        [ReadAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_LoyaltyNotification] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltyNotification_Data] CHECK (ISJSON([Data]) = 1),
        CONSTRAINT [CK_LoyaltyNotification_Type] CHECK ([Type] IN ('points_earned', 'points_redeemed', 'expiry_reminder', 'points_expired', 'promo', 'raffle_win')),
        CONSTRAINT [FK_LoyaltyNotification_LoyaltyMember_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [LoyaltyMember] ([CustomerId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyPointLot] (
        [Id] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [Source] varchar(32) NOT NULL,
        [SourceRef] uniqueidentifier NULL,
        [PointsEarned] int NOT NULL,
        [PointsRemaining] int NOT NULL,
        [EarnedAt] datetimeoffset NOT NULL,
        [ExpiresAt] datetimeoffset NOT NULL,
        [Status] varchar(32) NOT NULL,
        [RemindedAt] datetimeoffset NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_LoyaltyPointLot] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltyPointLot_Points] CHECK ([PointsEarned] > 0 AND [PointsRemaining] >= 0 AND [PointsRemaining] <= [PointsEarned]),
        CONSTRAINT [CK_LoyaltyPointLot_Source] CHECK ([Source] IN ('earn', 'adjust', 'raffle_prize', 'restore')),
        CONSTRAINT [CK_LoyaltyPointLot_Status] CHECK ([Status] IN ('active', 'depleted', 'expired')),
        CONSTRAINT [CK_LoyaltyPointLot_StatusPoints] CHECK (([Status] = 'active' AND [PointsRemaining] > 0) OR ([Status] <> 'active' AND [PointsRemaining] = 0)),
        CONSTRAINT [FK_LoyaltyPointLot_LoyaltyMember_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [LoyaltyMember] ([CustomerId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyTransaction] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [PosRef] varchar(64) NOT NULL,
        [CustomerId] uniqueidentifier NULL,
        [Source] varchar(32) NOT NULL,
        [GrossCents] bigint NOT NULL,
        [DiscountCents] bigint NOT NULL,
        [TaxCents] bigint NOT NULL,
        [PointsRedeemed] int NOT NULL,
        [PointsValueCents] bigint NOT NULL,
        [NetPaidCents] bigint NOT NULL,
        [EligibleCents] bigint NOT NULL,
        [PointsEarned] int NOT NULL,
        [Status] varchar(32) NOT NULL,
        [OccurredAt] datetimeoffset NOT NULL,
        [CashierId] uniqueidentifier NULL,
        [VoidedAt] datetimeoffset NULL,
        [VoidedBy] uniqueidentifier NULL,
        CONSTRAINT [PK_LoyaltyTransaction] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltyTransaction_Amounts] CHECK ([GrossCents] >= 0 AND [DiscountCents] >= 0 AND [DiscountCents] <= [GrossCents] AND [TaxCents] >= 0 AND [PointsValueCents] >= 0 AND [NetPaidCents] >= 0 AND [EligibleCents] >= 0),
        CONSTRAINT [CK_LoyaltyTransaction_MemberPoints] CHECK ([CustomerId] IS NOT NULL OR ([PointsRedeemed] = 0 AND [PointsEarned] = 0)),
        CONSTRAINT [CK_LoyaltyTransaction_Points] CHECK ([PointsRedeemed] >= 0 AND [PointsEarned] >= 0),
        CONSTRAINT [CK_LoyaltyTransaction_Source] CHECK ([Source] IN ('simulator', 'batch', 'realtime')),
        CONSTRAINT [CK_LoyaltyTransaction_Status] CHECK ([Status] IN ('completed', 'voided')),
        CONSTRAINT [FK_LoyaltyTransaction_Location_StoreId] FOREIGN KEY ([StoreId]) REFERENCES [Location] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyTransaction_LoyaltyMember_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [LoyaltyMember] ([CustomerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyTransaction_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyTransaction_User_CashierId] FOREIGN KEY ([CashierId]) REFERENCES [User] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyTransaction_User_VoidedBy] FOREIGN KEY ([VoidedBy]) REFERENCES [User] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyPromotionStore] (
        [PromotionId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_LoyaltyPromotionStore] PRIMARY KEY ([PromotionId], [StoreId]),
        CONSTRAINT [FK_LoyaltyPromotionStore_Location_StoreId] FOREIGN KEY ([StoreId]) REFERENCES [Location] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyPromotionStore_LoyaltyPromotion_PromotionId] FOREIGN KEY ([PromotionId]) REFERENCES [LoyaltyPromotion] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyRaffleContribution] (
        [Id] uniqueidentifier NOT NULL,
        [RaffleId] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [LotId] uniqueidentifier NOT NULL,
        [ExpiredPoints] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_LoyaltyRaffleContribution] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltyRaffleContribution_ExpiredPoints] CHECK ([ExpiredPoints] > 0),
        CONSTRAINT [FK_LoyaltyRaffleContribution_LoyaltyMember_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [LoyaltyMember] ([CustomerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyRaffleContribution_LoyaltyPointLot_LotId] FOREIGN KEY ([LotId]) REFERENCES [LoyaltyPointLot] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyRaffleContribution_LoyaltyRaffle_RaffleId] FOREIGN KEY ([RaffleId]) REFERENCES [LoyaltyRaffle] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyRaffleWinner] (
        [Id] uniqueidentifier NOT NULL,
        [RaffleId] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [Entries] int NOT NULL,
        [PrizeCents] bigint NOT NULL,
        [Payout] varchar(32) NOT NULL,
        [LotId] uniqueidentifier NULL,
        [VoucherCode] varchar(16) NULL,
        CONSTRAINT [PK_LoyaltyRaffleWinner] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltyRaffleWinner_Entries] CHECK ([Entries] > 0 AND [PrizeCents] > 0),
        CONSTRAINT [CK_LoyaltyRaffleWinner_Payout] CHECK ([Payout] IN ('points', 'voucher')),
        CONSTRAINT [CK_LoyaltyRaffleWinner_Prize] CHECK (([Payout] = 'points' AND [LotId] IS NOT NULL) OR ([Payout] = 'voucher' AND [VoucherCode] IS NOT NULL)),
        CONSTRAINT [FK_LoyaltyRaffleWinner_LoyaltyMember_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [LoyaltyMember] ([CustomerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyRaffleWinner_LoyaltyPointLot_LotId] FOREIGN KEY ([LotId]) REFERENCES [LoyaltyPointLot] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyRaffleWinner_LoyaltyRaffle_RaffleId] FOREIGN KEY ([RaffleId]) REFERENCES [LoyaltyRaffle] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyRefundException] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [TransactionId] uniqueidentifier NOT NULL,
        [RefundCents] bigint NOT NULL,
        [Note] nvarchar(1000) NOT NULL,
        [Status] varchar(32) NOT NULL,
        [SuggestedReversePoints] int NOT NULL,
        [SuggestedRestorePoints] int NOT NULL,
        [FinalReversePoints] int NULL,
        [FinalRestorePoints] int NULL,
        [ShortfallPoints] int NOT NULL,
        [LoggedBy] uniqueidentifier NOT NULL,
        [LoggedAt] datetimeoffset NOT NULL,
        [DecidedBy] uniqueidentifier NULL,
        [DecidedAt] datetimeoffset NULL,
        CONSTRAINT [PK_LoyaltyRefundException] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltyRefundException_Points] CHECK ([SuggestedReversePoints] >= 0 AND [SuggestedRestorePoints] >= 0 AND [ShortfallPoints] >= 0 AND ([FinalReversePoints] IS NULL OR [FinalReversePoints] >= 0) AND ([FinalRestorePoints] IS NULL OR [FinalRestorePoints] >= 0)),
        CONSTRAINT [CK_LoyaltyRefundException_RefundCents] CHECK ([RefundCents] > 0),
        CONSTRAINT [CK_LoyaltyRefundException_Status] CHECK ([Status] IN ('logged', 'approved', 'rejected')),
        CONSTRAINT [FK_LoyaltyRefundException_LoyaltyTransaction_TransactionId] FOREIGN KEY ([TransactionId]) REFERENCES [LoyaltyTransaction] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyRefundException_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyRefundException_User_DecidedBy] FOREIGN KEY ([DecidedBy]) REFERENCES [User] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyRefundException_User_LoggedBy] FOREIGN KEY ([LoggedBy]) REFERENCES [User] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyTransactionLine] (
        [Id] uniqueidentifier NOT NULL,
        [TransactionId] uniqueidentifier NOT NULL,
        [Sku] varchar(32) NOT NULL,
        [Description] nvarchar(200) NOT NULL,
        [Category] varchar(32) NOT NULL,
        [Qty] decimal(9,3) NOT NULL,
        [UnitPriceCents] bigint NOT NULL,
        [LineTotalCents] bigint NOT NULL,
        CONSTRAINT [PK_LoyaltyTransactionLine] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltyTransactionLine_Amounts] CHECK ([Qty] > 0 AND [UnitPriceCents] >= 0 AND [LineTotalCents] >= 0),
        CONSTRAINT [FK_LoyaltyTransactionLine_LoyaltyTransaction_TransactionId] FOREIGN KEY ([TransactionId]) REFERENCES [LoyaltyTransaction] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE TABLE [LoyaltyLedgerEntry] (
        [Id] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [EntryType] varchar(32) NOT NULL,
        [Points] int NOT NULL,
        [LotId] uniqueidentifier NULL,
        [TransactionId] uniqueidentifier NULL,
        [RaffleId] uniqueidentifier NULL,
        [RefundExceptionId] uniqueidentifier NULL,
        [Reason] nvarchar(500) NULL,
        [CreatedBy] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_LoyaltyLedgerEntry] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltyLedgerEntry_EntryType] CHECK ([EntryType] IN ('EARN', 'REDEEM', 'EXPIRE', 'ADJUST', 'REVERSAL', 'RAFFLE_PRIZE')),
        CONSTRAINT [CK_LoyaltyLedgerEntry_Points] CHECK ([Points] <> 0),
        CONSTRAINT [FK_LoyaltyLedgerEntry_LoyaltyMember_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [LoyaltyMember] ([CustomerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyLedgerEntry_LoyaltyPointLot_LotId] FOREIGN KEY ([LotId]) REFERENCES [LoyaltyPointLot] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyLedgerEntry_LoyaltyRaffle_RaffleId] FOREIGN KEY ([RaffleId]) REFERENCES [LoyaltyRaffle] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyLedgerEntry_LoyaltyRefundException_RefundExceptionId] FOREIGN KEY ([RefundExceptionId]) REFERENCES [LoyaltyRefundException] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyLedgerEntry_LoyaltyTransaction_TransactionId] FOREIGN KEY ([TransactionId]) REFERENCES [LoyaltyTransaction] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_LoyaltyLedgerEntry_User_CreatedBy] FOREIGN KEY ([CreatedBy]) REFERENCES [User] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyLedgerEntry_CreatedBy] ON [LoyaltyLedgerEntry] ([CreatedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyLedgerEntry_CustomerId_CreatedAt] ON [LoyaltyLedgerEntry] ([CustomerId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyLedgerEntry_LotId] ON [LoyaltyLedgerEntry] ([LotId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyLedgerEntry_RaffleId] ON [LoyaltyLedgerEntry] ([RaffleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyLedgerEntry_RefundExceptionId] ON [LoyaltyLedgerEntry] ([RefundExceptionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyLedgerEntry_TransactionId] ON [LoyaltyLedgerEntry] ([TransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE UNIQUE INDEX [IX_LoyaltyMember_OrganizationId_Email] ON [LoyaltyMember] ([OrganizationId], [Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE UNIQUE INDEX [IX_LoyaltyMember_OrganizationId_MemberCode] ON [LoyaltyMember] ([OrganizationId], [MemberCode]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE UNIQUE INDEX [IX_LoyaltyMember_OrganizationId_PhoneE164] ON [LoyaltyMember] ([OrganizationId], [PhoneE164]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyNotification_CustomerId_CreatedAt] ON [LoyaltyNotification] ([CustomerId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyOtpChallenge_OrganizationId_PhoneE164_Purpose_CreatedAt] ON [LoyaltyOtpChallenge] ([OrganizationId], [PhoneE164], [Purpose], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyPointLot_CustomerId_Status_ExpiresAt] ON [LoyaltyPointLot] ([CustomerId], [Status], [ExpiresAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyPointLot_Status_ExpiresAt] ON [LoyaltyPointLot] ([Status], [ExpiresAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyProgramSetting_UpdatedBy] ON [LoyaltyProgramSetting] ([UpdatedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyPromotion_OrganizationId_Active_EndsAt] ON [LoyaltyPromotion] ([OrganizationId], [Active], [EndsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyPromotionStore_StoreId] ON [LoyaltyPromotionStore] ([StoreId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyRaffle_DrawnBy] ON [LoyaltyRaffle] ([DrawnBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE UNIQUE INDEX [IX_LoyaltyRaffle_OrganizationId_PeriodStart] ON [LoyaltyRaffle] ([OrganizationId], [PeriodStart]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyRaffle_Status] ON [LoyaltyRaffle] ([Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyRaffleContribution_CustomerId] ON [LoyaltyRaffleContribution] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE UNIQUE INDEX [IX_LoyaltyRaffleContribution_LotId] ON [LoyaltyRaffleContribution] ([LotId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyRaffleContribution_RaffleId_CustomerId] ON [LoyaltyRaffleContribution] ([RaffleId], [CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyRaffleWinner_CustomerId] ON [LoyaltyRaffleWinner] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyRaffleWinner_LotId] ON [LoyaltyRaffleWinner] ([LotId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE UNIQUE INDEX [IX_LoyaltyRaffleWinner_RaffleId_CustomerId] ON [LoyaltyRaffleWinner] ([RaffleId], [CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyRefundException_DecidedBy] ON [LoyaltyRefundException] ([DecidedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyRefundException_LoggedBy] ON [LoyaltyRefundException] ([LoggedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyRefundException_OrganizationId_Status] ON [LoyaltyRefundException] ([OrganizationId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyRefundException_TransactionId] ON [LoyaltyRefundException] ([TransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE UNIQUE INDEX [IX_LoyaltyStoreProfile_OrganizationId_Code] ON [LoyaltyStoreProfile] ([OrganizationId], [Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyTransaction_CashierId] ON [LoyaltyTransaction] ([CashierId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyTransaction_CustomerId] ON [LoyaltyTransaction] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyTransaction_OrganizationId] ON [LoyaltyTransaction] ([OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyTransaction_StoreId_OccurredAt] ON [LoyaltyTransaction] ([StoreId], [OccurredAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE UNIQUE INDEX [IX_LoyaltyTransaction_StoreId_PosRef] ON [LoyaltyTransaction] ([StoreId], [PosRef]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyTransaction_VoidedBy] ON [LoyaltyTransaction] ([VoidedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    CREATE INDEX [IX_LoyaltyTransactionLine_TransactionId] ON [LoyaltyTransactionLine] ([TransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261217152552_LoyaltyProgram'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261217152552_LoyaltyProgram', N'10.0.14');
END;

COMMIT;
GO


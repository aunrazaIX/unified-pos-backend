BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    ALTER TABLE [Location] ADD [ReceiptFooter] nvarchar(500) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    ALTER TABLE [Location] ADD [ReceiptSettingsRevision] bigint NOT NULL DEFAULT CAST(0 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    ALTER TABLE [Location] ADD [ShowTaxBreakdown] bit NOT NULL DEFAULT CAST(1 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [ReceiptNumber] bigint NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [ShiftId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE TABLE [CashShift] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [RegisterId] uniqueidentifier NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [OpenedBy] uniqueidentifier NOT NULL,
        [OpenedByName] nvarchar(100) NOT NULL,
        [OpeningFloatCents] bigint NOT NULL,
        [PayInsCents] bigint NOT NULL,
        [PayOutsCents] bigint NOT NULL,
        [DropsCents] bigint NOT NULL,
        [ClosedOn] datetime2 NULL,
        [ClosedBy] uniqueidentifier NULL,
        [ClosedByName] nvarchar(100) NULL,
        [CashSalesCents] bigint NULL,
        [SalesCount] int NULL,
        [ExpectedCashCents] bigint NULL,
        [CountedCashCents] bigint NULL,
        [VarianceCents] bigint NULL,
        [CloseNote] nvarchar(500) NOT NULL,
        [Revision] bigint NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_CashShift] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_CashShift_Values] CHECK ([Revision] > 0 AND [OpeningFloatCents] BETWEEN 0 AND 10000000000 AND [PayInsCents] >= 0 AND [PayOutsCents] >= 0 AND [DropsCents] >= 0 AND (([ClosedOn] IS NULL AND [ClosedBy] IS NULL AND [CountedCashCents] IS NULL AND [ExpectedCashCents] IS NULL AND [VarianceCents] IS NULL) OR ([ClosedOn] IS NOT NULL AND [ClosedBy] IS NOT NULL AND [CountedCashCents] >= 0 AND [ExpectedCashCents] IS NOT NULL AND [VarianceCents] = [CountedCashCents] - [ExpectedCashCents]))),
        CONSTRAINT [FK_CashShift_Location_StoreId_OrganizationId] FOREIGN KEY ([StoreId], [OrganizationId]) REFERENCES [Location] ([Id], [OrganizationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CashShift_Register_RegisterId_StoreId] FOREIGN KEY ([RegisterId], [StoreId]) REFERENCES [Register] ([Id], [LocationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CashShift_User_OpenedBy] FOREIGN KEY ([OpenedBy]) REFERENCES [User] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE TABLE [StoreDayClose] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [BusinessDate] date NOT NULL,
        [TimeZoneId] nvarchar(100) NOT NULL,
        [WindowStartUtc] datetime2 NOT NULL,
        [WindowEndUtc] datetime2 NOT NULL,
        [ClosedBy] uniqueidentifier NOT NULL,
        [ClosedByName] nvarchar(100) NOT NULL,
        [ShiftCount] int NOT NULL,
        [ShiftVarianceCents] bigint NOT NULL,
        [Note] nvarchar(500) NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_StoreDayClose] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StoreDayClose_Location_StoreId_OrganizationId] FOREIGN KEY ([StoreId], [OrganizationId]) REFERENCES [Location] ([Id], [OrganizationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE TABLE [StoreReceiptCounter] (
        [Id] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [LastNumber] bigint NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_StoreReceiptCounter] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_StoreReceiptCounter_Values] CHECK ([LastNumber] >= 0),
        CONSTRAINT [FK_StoreReceiptCounter_Location_StoreId] FOREIGN KEY ([StoreId]) REFERENCES [Location] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE TABLE [CashMovement] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [ShiftId] uniqueidentifier NOT NULL,
        [Type] nvarchar(16) NOT NULL,
        [AmountCents] bigint NOT NULL,
        [Reason] nvarchar(200) NOT NULL,
        [ActorId] uniqueidentifier NOT NULL,
        [ActorName] nvarchar(100) NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_CashMovement] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_CashMovement_Values] CHECK ([Type] IN ('pay-in','pay-out','drop') AND [AmountCents] BETWEEN 1 AND 10000000000 AND LEN([Reason]) > 0),
        CONSTRAINT [FK_CashMovement_CashShift_ShiftId] FOREIGN KEY ([ShiftId]) REFERENCES [CashShift] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE TABLE [StoreDayCloseTotal] (
        [Id] uniqueidentifier NOT NULL,
        [DayCloseId] uniqueidentifier NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [SalesCount] int NOT NULL,
        [TotalCents] bigint NOT NULL,
        [TaxCents] bigint NOT NULL,
        [CashCents] bigint NOT NULL,
        [CardCents] bigint NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_StoreDayCloseTotal] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_StoreDayCloseTotal_Values] CHECK ([SalesCount] >= 0 AND [TotalCents] >= 0 AND [TaxCents] >= 0 AND [CashCents] >= 0 AND [CardCents] >= 0),
        CONSTRAINT [FK_StoreDayCloseTotal_StoreDayClose_DayCloseId] FOREIGN KEY ([DayCloseId]) REFERENCES [StoreDayClose] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE INDEX [IX_CheckoutDraft_OrganizationId_CompletedOn] ON [CheckoutDraft] ([OrganizationId], [CompletedOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE INDEX [IX_CheckoutDraft_ShiftId] ON [CheckoutDraft] ([ShiftId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_CheckoutDraft_StoreId_ReceiptNumber] ON [CheckoutDraft] ([StoreId], [ReceiptNumber]) WHERE [ReceiptNumber] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE INDEX [IX_CashMovement_ShiftId_CreatedOn] ON [CashMovement] ([ShiftId], [CreatedOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE INDEX [IX_CashShift_OpenedBy] ON [CashShift] ([OpenedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_CashShift_OpenRegister] ON [CashShift] ([RegisterId]) WHERE [ClosedOn] IS NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE INDEX [IX_CashShift_RegisterId_StoreId] ON [CashShift] ([RegisterId], [StoreId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE INDEX [IX_CashShift_StoreId_CreatedOn] ON [CashShift] ([StoreId], [CreatedOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE INDEX [IX_CashShift_StoreId_OrganizationId] ON [CashShift] ([StoreId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StoreDayClose_StoreId_BusinessDate] ON [StoreDayClose] ([StoreId], [BusinessDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE INDEX [IX_StoreDayClose_StoreId_OrganizationId] ON [StoreDayClose] ([StoreId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StoreDayCloseTotal_DayCloseId_Currency] ON [StoreDayCloseTotal] ([DayCloseId], [Currency]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StoreReceiptCounter_StoreId] ON [StoreReceiptCounter] ([StoreId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD CONSTRAINT [FK_CheckoutDraft_CashShift_ShiftId] FOREIGN KEY ([ShiftId]) REFERENCES [CashShift] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214223655_AlphaShiftsAndReceipts'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214223655_AlphaShiftsAndReceipts', N'10.0.14');
END;

COMMIT;
GO


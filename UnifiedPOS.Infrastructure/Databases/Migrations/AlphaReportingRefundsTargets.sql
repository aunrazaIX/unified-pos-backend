BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    ALTER TABLE [StockMovement] DROP CONSTRAINT [CK_StockMovement_Values];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    ALTER TABLE [Product] ADD [CostCents] bigint NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    ALTER TABLE [CheckoutDraftLine] ADD [UnitCostCents] bigint NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [CheckoutSeconds] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [CostCents] bigint NOT NULL DEFAULT CAST(0 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [LineCount] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [UncostedLineCount] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE TABLE [AlphaRefund] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [RegisterId] uniqueidentifier NOT NULL,
        [SaleId] uniqueidentifier NOT NULL,
        [SaleCashierId] uniqueidentifier NOT NULL,
        [Kind] nvarchar(8) NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [AmountCents] bigint NOT NULL,
        [TaxCents] bigint NOT NULL,
        [Method] nvarchar(16) NOT NULL,
        [ShiftId] uniqueidentifier NULL,
        [ReceiptNumber] bigint NOT NULL,
        [Reason] nvarchar(200) NOT NULL,
        [ActorId] uniqueidentifier NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_AlphaRefund] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_AlphaRefund_Values] CHECK ([Kind] IN ('refund','void') AND [Method] IN ('cash','card-external') AND [AmountCents] > 0 AND [TaxCents] BETWEEN 0 AND [AmountCents] AND [ReceiptNumber] > 0),
        CONSTRAINT [FK_AlphaRefund_CashShift_ShiftId] FOREIGN KEY ([ShiftId]) REFERENCES [CashShift] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_AlphaRefund_CheckoutDraft_SaleId] FOREIGN KEY ([SaleId]) REFERENCES [CheckoutDraft] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_AlphaRefund_Location_StoreId_OrganizationId] FOREIGN KEY ([StoreId], [OrganizationId]) REFERENCES [Location] ([Id], [OrganizationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE TABLE [RegisterOnlineInterval] (
        [Id] uniqueidentifier NOT NULL,
        [RegisterId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [StartedOn] datetime2 NOT NULL,
        [LastSeenOn] datetime2 NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_RegisterOnlineInterval] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_RegisterOnlineInterval_Range] CHECK ([LastSeenOn] >= [StartedOn]),
        CONSTRAINT [FK_RegisterOnlineInterval_Register_RegisterId] FOREIGN KEY ([RegisterId]) REFERENCES [Register] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE TABLE [RevenueTarget] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NULL,
        [Period] nvarchar(5) NOT NULL,
        [PeriodStart] date NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [TargetCents] bigint NOT NULL,
        [Revision] bigint NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_RevenueTarget] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_RevenueTarget_Values] CHECK ([Period] IN ('month','year') AND [TargetCents] BETWEEN 1 AND 10000000000 AND [Revision] > 0),
        CONSTRAINT [FK_RevenueTarget_Location_StoreId] FOREIGN KEY ([StoreId]) REFERENCES [Location] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_RevenueTarget_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE TABLE [AlphaRefundLine] (
        [Id] uniqueidentifier NOT NULL,
        [RefundId] uniqueidentifier NOT NULL,
        [SaleLineId] uniqueidentifier NOT NULL,
        [ProductId] uniqueidentifier NOT NULL,
        [CategoryId] uniqueidentifier NOT NULL,
        [Name] nvarchar(160) NOT NULL,
        [Sku] nvarchar(64) NOT NULL,
        [Quantity] int NOT NULL,
        [AmountCents] bigint NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_AlphaRefundLine] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_AlphaRefundLine_Values] CHECK ([Quantity] > 0 AND [AmountCents] >= 0),
        CONSTRAINT [FK_AlphaRefundLine_AlphaRefund_RefundId] FOREIGN KEY ([RefundId]) REFERENCES [AlphaRefund] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_AlphaRefundLine_CheckoutDraftLine_SaleLineId] FOREIGN KEY ([SaleLineId]) REFERENCES [CheckoutDraftLine] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    EXEC(N'ALTER TABLE [StockMovement] ADD CONSTRAINT [CK_StockMovement_Values] CHECK ([QuantityDelta] <> 0 AND [Reason] IN (''received'',''damaged'',''count'',''other'',''sale'',''refund'',''void'') AND (([Reason] = ''sale'' AND [DraftId] IS NOT NULL AND [QuantityDelta] < 0) OR ([Reason] IN (''refund'',''void'') AND [DraftId] IS NOT NULL AND [QuantityDelta] > 0) OR ([Reason] NOT IN (''sale'',''refund'',''void'') AND [DraftId] IS NULL)))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    EXEC(N'ALTER TABLE [Product] ADD CONSTRAINT [CK_Product_Cost] CHECK ([CostCents] IS NULL OR [CostCents] BETWEEN 0 AND 10000000000)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    EXEC(N'ALTER TABLE [CheckoutDraftLine] ADD CONSTRAINT [CK_CheckoutDraftLine_Cost] CHECK ([UnitCostCents] IS NULL OR [UnitCostCents] >= 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    EXEC(N'ALTER TABLE [CheckoutDraft] ADD CONSTRAINT [CK_CheckoutDraft_Reporting] CHECK ([CostCents] >= 0 AND [UncostedLineCount] >= 0 AND [LineCount] >= [UncostedLineCount] AND ([CheckoutSeconds] IS NULL OR [CheckoutSeconds] >= 0))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE INDEX [IX_AlphaRefund_OrganizationId_CreatedOn] ON [AlphaRefund] ([OrganizationId], [CreatedOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE INDEX [IX_AlphaRefund_SaleId] ON [AlphaRefund] ([SaleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE INDEX [IX_AlphaRefund_ShiftId] ON [AlphaRefund] ([ShiftId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE INDEX [IX_AlphaRefund_StoreId_OrganizationId] ON [AlphaRefund] ([StoreId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE INDEX [IX_AlphaRefundLine_RefundId] ON [AlphaRefundLine] ([RefundId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE INDEX [IX_AlphaRefundLine_SaleLineId] ON [AlphaRefundLine] ([SaleLineId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE INDEX [IX_RegisterOnlineInterval_RegisterId_LastSeenOn] ON [RegisterOnlineInterval] ([RegisterId], [LastSeenOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE INDEX [IX_RegisterOnlineInterval_StoreId_LastSeenOn] ON [RegisterOnlineInterval] ([StoreId], [LastSeenOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_RevenueTarget_OrganizationId_Period_PeriodStart_Currency] ON [RevenueTarget] ([OrganizationId], [Period], [PeriodStart], [Currency]) WHERE [StoreId] IS NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_RevenueTarget_OrganizationId_StoreId_Period_PeriodStart_Currency] ON [RevenueTarget] ([OrganizationId], [StoreId], [Period], [PeriodStart], [Currency]) WHERE [StoreId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    CREATE INDEX [IX_RevenueTarget_StoreId] ON [RevenueTarget] ([StoreId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215185725_AlphaReportingRefundsTargets'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261215185725_AlphaReportingRefundsTargets', N'10.0.14');
END;

COMMIT;
GO


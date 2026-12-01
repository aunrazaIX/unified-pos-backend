BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    ALTER TABLE [Location] ADD [TaxConfigurationRevision] bigint NOT NULL DEFAULT CAST(0 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    ALTER TABLE [Location] ADD [TaxEnabled] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    ALTER TABLE [Location] ADD [TaxMode] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    ALTER TABLE [Location] ADD [TaxRateBasisPoints] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [AppliedTaxConfigurationRevision] bigint NOT NULL DEFAULT CAST(0 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [SubtotalCents] bigint NOT NULL DEFAULT CAST(0 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [TaxAmountCents] bigint NOT NULL DEFAULT CAST(0 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [TaxEnabled] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [TaxMode] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [TaxRateBasisPoints] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    EXEC(N'UPDATE [CheckoutDraft] SET [SubtotalCents] = [TotalCents];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    CREATE TABLE [CheckoutQuote] (
        [Id] uniqueidentifier NOT NULL,
        [DraftId] uniqueidentifier NOT NULL,
        [CashierId] uniqueidentifier NOT NULL,
        [RegisterId] uniqueidentifier NOT NULL,
        [Fingerprint] nvarchar(64) NOT NULL,
        [ExpiresOn] datetime2 NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_CheckoutQuote] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    EXEC(N'ALTER TABLE [Location] ADD CONSTRAINT [CK_Location_AlphaTax] CHECK ([TaxRateBasisPoints] BETWEEN 0 AND 10000 AND [TaxMode] IN (0,1) AND [TaxConfigurationRevision] >= 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    EXEC(N'ALTER TABLE [CheckoutDraft] ADD CONSTRAINT [CK_CheckoutDraft_Tax] CHECK ([SubtotalCents] BETWEEN 0 AND 10000000000 AND [TaxAmountCents] BETWEEN 0 AND 10000000000 AND [SubtotalCents] + [TaxAmountCents] = [TotalCents] AND [TaxRateBasisPoints] BETWEEN 0 AND 10000 AND [TaxMode] IN (0,1) AND [AppliedTaxConfigurationRevision] >= 0 AND ([TaxEnabled] = 1 OR ([TaxAmountCents] = 0 AND [TaxRateBasisPoints] = 0)))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    CREATE INDEX [IX_CheckoutQuote_ExpiresOn] ON [CheckoutQuote] ([ExpiresOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201194257_AlphaStoreTax'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261201194257_AlphaStoreTax', N'10.0.14');
END;

COMMIT;
GO


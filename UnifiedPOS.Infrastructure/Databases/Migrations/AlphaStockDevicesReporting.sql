BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    ALTER TABLE [StoreStock] ADD [ReorderLevel] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    ALTER TABLE [Register] ADD [CardTerminalLabel] nvarchar(100) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    ALTER TABLE [Register] ADD [LastSeenAt] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    ALTER TABLE [Register] ADD [ReceiptPrinter] nvarchar(100) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    ALTER TABLE [Register] ADD [Scanner] nvarchar(100) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    ALTER TABLE [Location] ADD [Latitude] decimal(9,6) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    ALTER TABLE [Location] ADD [Longitude] decimal(9,6) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    CREATE TABLE [StockMovement] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [ProductId] uniqueidentifier NOT NULL,
        [QuantityDelta] decimal(19,4) NOT NULL,
        [ResultingOnHand] decimal(19,4) NOT NULL,
        [Reason] nvarchar(16) NOT NULL,
        [Note] nvarchar(500) NOT NULL,
        [ActorId] uniqueidentifier NOT NULL,
        [DraftId] uniqueidentifier NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_StockMovement] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_StockMovement_Values] CHECK ([QuantityDelta] <> 0 AND [Reason] IN ('received','damaged','count','other','sale') AND (([Reason] = 'sale' AND [DraftId] IS NOT NULL AND [QuantityDelta] < 0) OR ([Reason] <> 'sale' AND [DraftId] IS NULL))),
        CONSTRAINT [FK_StockMovement_CheckoutDraft_DraftId] FOREIGN KEY ([DraftId]) REFERENCES [CheckoutDraft] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockMovement_Location_StoreId_OrganizationId] FOREIGN KEY ([StoreId], [OrganizationId]) REFERENCES [Location] ([Id], [OrganizationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockMovement_Product_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Product] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    EXEC(N'ALTER TABLE [StoreStock] ADD CONSTRAINT [CK_StoreStock_ReorderLevel] CHECK ([ReorderLevel] BETWEEN 0 AND 1000000)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    EXEC(N'ALTER TABLE [Location] ADD CONSTRAINT [CK_Location_Coordinates] CHECK (([Latitude] IS NULL AND [Longitude] IS NULL) OR ([Latitude] BETWEEN -90 AND 90 AND [Longitude] BETWEEN -180 AND 180))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    CREATE INDEX [IX_StockMovement_DraftId] ON [StockMovement] ([DraftId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    CREATE INDEX [IX_StockMovement_ProductId] ON [StockMovement] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    CREATE INDEX [IX_StockMovement_StoreId_OrganizationId] ON [StockMovement] ([StoreId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    CREATE INDEX [IX_StockMovement_StoreId_ProductId_CreatedOn] ON [StockMovement] ([StoreId], [ProductId], [CreatedOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224403_AlphaStockDevicesReporting'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214224403_AlphaStockDevicesReporting', N'10.0.14');
END;

COMMIT;
GO


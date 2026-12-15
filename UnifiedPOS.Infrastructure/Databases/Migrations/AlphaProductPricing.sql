BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    ALTER TABLE [Product] ADD [Currency] nvarchar(3) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    ALTER TABLE [Product] ADD [PriceCents] bigint NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    ALTER TABLE [Product] ADD [Revision] bigint NOT NULL DEFAULT CAST(1 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    ALTER TABLE [CheckoutDraftLine] ADD [PriceOverrideReason] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    ALTER TABLE [CheckoutDraftLine] ADD [PriceSource] nvarchar(16) NOT NULL DEFAULT N'catalog';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    ALTER TABLE [CheckoutDraftLine] ADD [ServerPriceCents] bigint NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    EXEC(N'UPDATE p SET p.PriceCents = CAST(ROUND(p.Price * 100, 0) AS bigint), p.Currency = o.Currency
    FROM [Product] p INNER JOIN [Organization] o ON o.Id = p.OrganizationId
    WHERE p.Price > 0 AND p.Price * 100 <= 10000000000;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    EXEC(N'UPDATE [CheckoutDraftLine] SET [PriceSource] = ''override'';');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    CREATE TABLE [StoreProductPrice] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [ProductId] uniqueidentifier NOT NULL,
        [PriceCents] bigint NULL,
        [Currency] nvarchar(3) NOT NULL,
        [Revision] bigint NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_StoreProductPrice] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_StoreProductPrice_Values] CHECK (([PriceCents] IS NULL OR [PriceCents] BETWEEN 0 AND 10000000000) AND [Revision] > 0),
        CONSTRAINT [FK_StoreProductPrice_Location_StoreId_OrganizationId] FOREIGN KEY ([StoreId], [OrganizationId]) REFERENCES [Location] ([Id], [OrganizationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StoreProductPrice_Product_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Product] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    EXEC(N'ALTER TABLE [Product] ADD CONSTRAINT [CK_Product_AlphaPrice] CHECK (([PriceCents] IS NULL OR ([PriceCents] BETWEEN 0 AND 10000000000 AND [Currency] IS NOT NULL)) AND [Revision] > 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    EXEC(N'ALTER TABLE [CheckoutDraftLine] ADD CONSTRAINT [CK_CheckoutDraftLine_PriceSource] CHECK ([PriceSource] IN (''catalog'',''override'') AND ([ServerPriceCents] IS NULL OR [ServerPriceCents] BETWEEN 0 AND 10000000000) AND ([PriceSource] = ''override'' OR ([ServerPriceCents] IS NOT NULL AND [ServerPriceCents] = [UnitPriceCents])))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    CREATE INDEX [IX_StoreProductPrice_ProductId] ON [StoreProductPrice] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    CREATE INDEX [IX_StoreProductPrice_StoreId_OrganizationId] ON [StoreProductPrice] ([StoreId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StoreProductPrice_StoreId_ProductId] ON [StoreProductPrice] ([StoreId], [ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214202235_AlphaProductPricing'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214202235_AlphaProductPricing', N'10.0.14');
END;

COMMIT;
GO


BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    IF EXISTS (SELECT 1 FROM [Product] p LEFT JOIN [Location] l ON l.[Id] = p.[SubmittedAtLocationId] AND l.[OrganizationId] = p.[OrganizationId] WHERE p.[SubmittedAtLocationId] IS NOT NULL AND l.[Id] IS NULL) THROW 51000, 'Review invalid product origin references before applying FrontendAlpha. No records were changed.', 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    ALTER TABLE [Session] ADD [SelectedStoreId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    ALTER TABLE [Product] ADD [Description] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    ALTER TABLE [Product] ADD [NormalizedName] nvarchar(800) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    ALTER TABLE [Product] ADD [SyncedOn] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    ALTER TABLE [User] ADD CONSTRAINT [AK_User_Id_OrganizationId] UNIQUE ([Id], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    ALTER TABLE [Register] ADD CONSTRAINT [AK_Register_Id_LocationId] UNIQUE ([Id], [LocationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    ALTER TABLE [Location] ADD CONSTRAINT [AK_Location_Id_OrganizationId] UNIQUE ([Id], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    CREATE TABLE [CheckoutDraft] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [RegisterId] uniqueidentifier NOT NULL,
        [CashierId] uniqueidentifier NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [CashierName] nvarchar(1000) NOT NULL,
        [RegisterName] nvarchar(1000) NOT NULL,
        [TotalCents] bigint NOT NULL,
        [PlannedCashCents] bigint NOT NULL,
        [PlannedCardCents] bigint NOT NULL,
        [Revision] bigint NOT NULL,
        [DeletedOn] datetime2 NULL,
        [CompletedOn] datetime2 NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_CheckoutDraft] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_CheckoutDraft_Amounts] CHECK ([TotalCents] >= 0 AND [TotalCents] <= 10000000000 AND [PlannedCashCents] >= 0 AND [PlannedCardCents] >= 0 AND [PlannedCashCents] + [PlannedCardCents] = [TotalCents] AND [Revision] > 0),
        CONSTRAINT [FK_CheckoutDraft_Location_StoreId] FOREIGN KEY ([StoreId]) REFERENCES [Location] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CheckoutDraft_Location_StoreId_OrganizationId] FOREIGN KEY ([StoreId], [OrganizationId]) REFERENCES [Location] ([Id], [OrganizationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CheckoutDraft_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CheckoutDraft_Register_RegisterId] FOREIGN KEY ([RegisterId]) REFERENCES [Register] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CheckoutDraft_Register_RegisterId_StoreId] FOREIGN KEY ([RegisterId], [StoreId]) REFERENCES [Register] ([Id], [LocationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CheckoutDraft_User_CashierId] FOREIGN KEY ([CashierId]) REFERENCES [User] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CheckoutDraft_User_CashierId_OrganizationId] FOREIGN KEY ([CashierId], [OrganizationId]) REFERENCES [User] ([Id], [OrganizationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    CREATE TABLE [CheckoutDraftLine] (
        [Id] uniqueidentifier NOT NULL,
        [CheckoutDraftId] uniqueidentifier NOT NULL,
        [ProductId] uniqueidentifier NOT NULL,
        [Name] nvarchar(1000) NOT NULL,
        [Sku] nvarchar(1000) NOT NULL,
        [Quantity] int NOT NULL,
        [UnitPriceCents] bigint NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_CheckoutDraftLine] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_CheckoutDraftLine_Values] CHECK ([Quantity] BETWEEN 1 AND 999 AND [UnitPriceCents] BETWEEN 0 AND 10000000000),
        CONSTRAINT [FK_CheckoutDraftLine_CheckoutDraft_CheckoutDraftId] FOREIGN KEY ([CheckoutDraftId]) REFERENCES [CheckoutDraft] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_CheckoutDraftLine_Product_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Product] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    CREATE INDEX [IX_Session_SelectedStoreId] ON [Session] ([SelectedStoreId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Product_OrganizationId_NormalizedName] ON [Product] ([OrganizationId], [NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    CREATE INDEX [IX_Product_SubmittedAtLocationId] ON [Product] ([SubmittedAtLocationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    CREATE INDEX [IX_CheckoutDraft_CashierId_OrganizationId] ON [CheckoutDraft] ([CashierId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    CREATE INDEX [IX_CheckoutDraft_OrganizationId_StoreId_CashierId_CompletedOn] ON [CheckoutDraft] ([OrganizationId], [StoreId], [CashierId], [CompletedOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    CREATE INDEX [IX_CheckoutDraft_RegisterId_StoreId] ON [CheckoutDraft] ([RegisterId], [StoreId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    CREATE INDEX [IX_CheckoutDraft_StoreId_OrganizationId] ON [CheckoutDraft] ([StoreId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CheckoutDraftLine_CheckoutDraftId_ProductId] ON [CheckoutDraftLine] ([CheckoutDraftId], [ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    CREATE INDEX [IX_CheckoutDraftLine_ProductId] ON [CheckoutDraftLine] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    ALTER TABLE [Product] ADD CONSTRAINT [FK_Product_Location_SubmittedAtLocationId] FOREIGN KEY ([SubmittedAtLocationId]) REFERENCES [Location] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    ALTER TABLE [Session] ADD CONSTRAINT [FK_Session_Location_SelectedStoreId] FOREIGN KEY ([SelectedStoreId]) REFERENCES [Location] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130104656_FrontendAlpha'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130104656_FrontendAlpha', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130105259_AlphaAccountAndStoreMetadata'
)
BEGIN
    ALTER TABLE [User] ADD [DisplayName] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130105259_AlphaAccountAndStoreMetadata'
)
BEGIN
    ALTER TABLE [Location] ADD [City] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130105259_AlphaAccountAndStoreMetadata'
)
BEGIN
    ALTER TABLE [Location] ADD [Country] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130105259_AlphaAccountAndStoreMetadata'
)
BEGIN
    ALTER TABLE [Location] ADD [PostalCode] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130105259_AlphaAccountAndStoreMetadata'
)
BEGIN
    ALTER TABLE [Location] ADD [ReceiptSettingsNotes] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130105259_AlphaAccountAndStoreMetadata'
)
BEGIN
    ALTER TABLE [Location] ADD [Region] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130105259_AlphaAccountAndStoreMetadata'
)
BEGIN
    ALTER TABLE [Location] ADD [TaxSettingsNotes] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130105259_AlphaAccountAndStoreMetadata'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130105259_AlphaAccountAndStoreMetadata', N'10.0.14');
END;

COMMIT;
GO


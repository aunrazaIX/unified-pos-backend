BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    ALTER TABLE [DiscountConfigurationVersion] DROP CONSTRAINT [CK_DiscountConfigurationVersion_Values];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    ALTER TABLE [DiscountConfiguration] DROP CONSTRAINT [CK_DiscountConfiguration_State];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    ALTER TABLE [Organization] ADD [CashierManualDiscountLimitBasisPoints] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    ALTER TABLE [Organization] ADD [DiscountSettingsRevision] bigint NOT NULL DEFAULT CAST(0 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [DiscountCents] bigint NOT NULL DEFAULT CAST(0 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    CREATE TABLE [DiscountApproval] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [RegisterId] uniqueidentifier NOT NULL,
        [DraftId] uniqueidentifier NOT NULL,
        [ApprovedBy] uniqueidentifier NOT NULL,
        [MaxBasisPoints] int NOT NULL,
        [Reason] nvarchar(200) NOT NULL,
        [ExpiresOn] datetime2 NOT NULL,
        [UsedOn] datetime2 NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_DiscountApproval] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_DiscountApproval_Values] CHECK ([MaxBasisPoints] BETWEEN 1 AND 10000),
        CONSTRAINT [FK_DiscountApproval_Location_StoreId_OrganizationId] FOREIGN KEY ([StoreId], [OrganizationId]) REFERENCES [Location] ([Id], [OrganizationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DiscountApproval_Register_RegisterId_StoreId] FOREIGN KEY ([RegisterId], [StoreId]) REFERENCES [Register] ([Id], [LocationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DiscountApproval_User_ApprovedBy] FOREIGN KEY ([ApprovedBy]) REFERENCES [User] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    CREATE TABLE [CheckoutDraftDiscount] (
        [Id] uniqueidentifier NOT NULL,
        [CheckoutDraftId] uniqueidentifier NOT NULL,
        [DiscountId] uniqueidentifier NULL,
        [DiscountRevision] bigint NULL,
        [Name] nvarchar(100) NOT NULL,
        [Source] nvarchar(16) NOT NULL,
        [AmountCents] bigint NOT NULL,
        [Reason] nvarchar(200) NULL,
        [ApprovalId] uniqueidentifier NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_CheckoutDraftDiscount] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_CheckoutDraftDiscount_Values] CHECK ([AmountCents] > 0 AND [Source] IN ('automatic','coupon','manual','cashier')),
        CONSTRAINT [FK_CheckoutDraftDiscount_CheckoutDraft_CheckoutDraftId] FOREIGN KEY ([CheckoutDraftId]) REFERENCES [CheckoutDraft] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CheckoutDraftDiscount_DiscountApproval_ApprovalId] FOREIGN KEY ([ApprovalId]) REFERENCES [DiscountApproval] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CheckoutDraftDiscount_DiscountConfiguration_DiscountId] FOREIGN KEY ([DiscountId]) REFERENCES [DiscountConfiguration] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    EXEC(N'ALTER TABLE [Organization] ADD CONSTRAINT [CK_Organization_ManualDiscountLimit] CHECK ([CashierManualDiscountLimitBasisPoints] BETWEEN 0 AND 10000 AND [DiscountSettingsRevision] >= 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    EXEC(N'ALTER TABLE [DiscountConfigurationVersion] ADD CONSTRAINT [CK_DiscountConfigurationVersion_Values] CHECK ([Revision] > 0 AND [State] IN (''draft'',''configured'',''active'',''paused'',''archived'') AND ISJSON([ConfigurationJson]) = 1)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    EXEC(N'ALTER TABLE [DiscountConfiguration] ADD CONSTRAINT [CK_DiscountConfiguration_State] CHECK ([Revision] > 0 AND [State] IN (''draft'',''configured'',''active'',''paused'',''archived'') AND ISJSON([ConfigurationJson]) = 1)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    EXEC(N'ALTER TABLE [CheckoutDraft] ADD CONSTRAINT [CK_CheckoutDraft_Discount] CHECK ([DiscountCents] >= 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    CREATE INDEX [IX_CheckoutDraftDiscount_ApprovalId] ON [CheckoutDraftDiscount] ([ApprovalId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    CREATE INDEX [IX_CheckoutDraftDiscount_CheckoutDraftId] ON [CheckoutDraftDiscount] ([CheckoutDraftId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    CREATE INDEX [IX_CheckoutDraftDiscount_DiscountId] ON [CheckoutDraftDiscount] ([DiscountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    CREATE INDEX [IX_DiscountApproval_ApprovedBy] ON [DiscountApproval] ([ApprovedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    CREATE INDEX [IX_DiscountApproval_DraftId_ExpiresOn] ON [DiscountApproval] ([DraftId], [ExpiresOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    CREATE INDEX [IX_DiscountApproval_RegisterId_StoreId] ON [DiscountApproval] ([RegisterId], [StoreId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    CREATE INDEX [IX_DiscountApproval_StoreId_OrganizationId] ON [DiscountApproval] ([StoreId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214225456_AlphaCheckoutDiscounts'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214225456_AlphaCheckoutDiscounts', N'10.0.14');
END;

COMMIT;
GO


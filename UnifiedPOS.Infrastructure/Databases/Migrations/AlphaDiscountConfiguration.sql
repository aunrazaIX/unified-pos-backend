BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    ALTER TABLE [Product] ADD CONSTRAINT [AK_Product_Id_OrganizationId] UNIQUE ([Id], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    ALTER TABLE [Category] ADD CONSTRAINT [AK_Category_Id_OrganizationId] UNIQUE ([Id], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE TABLE [DiscountConfiguration] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [Type] nvarchar(32) NOT NULL,
        [State] nvarchar(16) NOT NULL,
        [Revision] bigint NOT NULL,
        [Coupon] nvarchar(64) NULL,
        [ConfigurationJson] nvarchar(max) NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_DiscountConfiguration] PRIMARY KEY ([Id]),
        CONSTRAINT [AK_DiscountConfiguration_Id_OrganizationId] UNIQUE ([Id], [OrganizationId]),
        CONSTRAINT [CK_DiscountConfiguration_State] CHECK ([Revision] > 0 AND [State] IN ('draft','configured','paused','archived') AND ISJSON([ConfigurationJson]) = 1),
        CONSTRAINT [FK_DiscountConfiguration_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE TABLE [DiscountExclusionPolicy] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [Revision] bigint NOT NULL,
        [ProductIdsJson] nvarchar(max) NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_DiscountExclusionPolicy] PRIMARY KEY ([Id]),
        CONSTRAINT [AK_DiscountExclusionPolicy_Id_OrganizationId] UNIQUE ([Id], [OrganizationId]),
        CONSTRAINT [CK_DiscountExclusionPolicy_Values] CHECK ([Revision] > 0 AND ISJSON([ProductIdsJson]) = 1),
        CONSTRAINT [FK_DiscountExclusionPolicy_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE TABLE [DiscountConfigurationVersion] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [DiscountId] uniqueidentifier NOT NULL,
        [Revision] bigint NOT NULL,
        [State] nvarchar(16) NOT NULL,
        [ConfigurationJson] nvarchar(max) NOT NULL,
        [ActorId] uniqueidentifier NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_DiscountConfigurationVersion] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_DiscountConfigurationVersion_Values] CHECK ([Revision] > 0 AND [State] IN ('draft','configured','paused','archived') AND ISJSON([ConfigurationJson]) = 1),
        CONSTRAINT [FK_DiscountConfigurationVersion_DiscountConfiguration_DiscountId_OrganizationId] FOREIGN KEY ([DiscountId], [OrganizationId]) REFERENCES [DiscountConfiguration] ([Id], [OrganizationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE TABLE [DiscountExclusionPolicyVersion] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [PolicyId] uniqueidentifier NOT NULL,
        [Revision] bigint NOT NULL,
        [ProductIdsJson] nvarchar(max) NOT NULL,
        [ActorId] uniqueidentifier NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_DiscountExclusionPolicyVersion] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_DiscountExclusionPolicyVersion_Values] CHECK ([Revision] > 0 AND ISJSON([ProductIdsJson]) = 1),
        CONSTRAINT [FK_DiscountExclusionPolicyVersion_DiscountExclusionPolicy_PolicyId_OrganizationId] FOREIGN KEY ([PolicyId], [OrganizationId]) REFERENCES [DiscountExclusionPolicy] ([Id], [OrganizationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE TABLE [DiscountReference] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [DiscountId] uniqueidentifier NULL,
        [PolicyId] uniqueidentifier NULL,
        [Kind] nvarchar(32) NOT NULL,
        [ProductId] uniqueidentifier NULL,
        [CategoryId] uniqueidentifier NULL,
        [StoreId] uniqueidentifier NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_DiscountReference] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_DiscountReference_Shape] CHECK ((([DiscountId] IS NOT NULL AND [PolicyId] IS NULL AND [Kind] <> 'global-product') OR ([DiscountId] IS NULL AND [PolicyId] IS NOT NULL AND [Kind] = 'global-product')) AND (([ProductId] IS NOT NULL AND [CategoryId] IS NULL AND [StoreId] IS NULL AND [Kind] IN ('qualifying-product','qualifying-excluded-product','reward-product','reward-excluded-product','global-product')) OR ([CategoryId] IS NOT NULL AND [ProductId] IS NULL AND [StoreId] IS NULL AND [Kind] IN ('qualifying-category','qualifying-excluded-category','reward-category','reward-excluded-category')) OR ([StoreId] IS NOT NULL AND [ProductId] IS NULL AND [CategoryId] IS NULL AND [Kind] = 'store'))),
        CONSTRAINT [FK_DiscountReference_Category_CategoryId_OrganizationId] FOREIGN KEY ([CategoryId], [OrganizationId]) REFERENCES [Category] ([Id], [OrganizationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DiscountReference_DiscountConfiguration_DiscountId_OrganizationId] FOREIGN KEY ([DiscountId], [OrganizationId]) REFERENCES [DiscountConfiguration] ([Id], [OrganizationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DiscountReference_DiscountExclusionPolicy_PolicyId_OrganizationId] FOREIGN KEY ([PolicyId], [OrganizationId]) REFERENCES [DiscountExclusionPolicy] ([Id], [OrganizationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DiscountReference_Location_StoreId_OrganizationId] FOREIGN KEY ([StoreId], [OrganizationId]) REFERENCES [Location] ([Id], [OrganizationId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DiscountReference_Product_ProductId_OrganizationId] FOREIGN KEY ([ProductId], [OrganizationId]) REFERENCES [Product] ([Id], [OrganizationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_DiscountConfiguration_OrganizationId_Coupon] ON [DiscountConfiguration] ([OrganizationId], [Coupon]) WHERE [Coupon] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE INDEX [IX_DiscountConfiguration_OrganizationId_Name_Id] ON [DiscountConfiguration] ([OrganizationId], [Name], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE INDEX [IX_DiscountConfigurationVersion_DiscountId_OrganizationId] ON [DiscountConfigurationVersion] ([DiscountId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DiscountConfigurationVersion_DiscountId_Revision] ON [DiscountConfigurationVersion] ([DiscountId], [Revision]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DiscountExclusionPolicy_OrganizationId] ON [DiscountExclusionPolicy] ([OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE INDEX [IX_DiscountExclusionPolicyVersion_PolicyId_OrganizationId] ON [DiscountExclusionPolicyVersion] ([PolicyId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DiscountExclusionPolicyVersion_PolicyId_Revision] ON [DiscountExclusionPolicyVersion] ([PolicyId], [Revision]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE INDEX [IX_DiscountReference_CategoryId_OrganizationId] ON [DiscountReference] ([CategoryId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_DiscountReference_DiscountId_Kind_CategoryId] ON [DiscountReference] ([DiscountId], [Kind], [CategoryId]) WHERE [DiscountId] IS NOT NULL AND [CategoryId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_DiscountReference_DiscountId_Kind_ProductId] ON [DiscountReference] ([DiscountId], [Kind], [ProductId]) WHERE [DiscountId] IS NOT NULL AND [ProductId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_DiscountReference_DiscountId_Kind_StoreId] ON [DiscountReference] ([DiscountId], [Kind], [StoreId]) WHERE [DiscountId] IS NOT NULL AND [StoreId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE INDEX [IX_DiscountReference_DiscountId_OrganizationId] ON [DiscountReference] ([DiscountId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE INDEX [IX_DiscountReference_PolicyId_OrganizationId] ON [DiscountReference] ([PolicyId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_DiscountReference_PolicyId_ProductId] ON [DiscountReference] ([PolicyId], [ProductId]) WHERE [PolicyId] IS NOT NULL AND [ProductId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE INDEX [IX_DiscountReference_ProductId_OrganizationId] ON [DiscountReference] ([ProductId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    CREATE INDEX [IX_DiscountReference_StoreId_OrganizationId] ON [DiscountReference] ([StoreId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203220348_AlphaDiscountConfiguration'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261203220348_AlphaDiscountConfiguration', N'10.0.14');
END;

COMMIT;
GO


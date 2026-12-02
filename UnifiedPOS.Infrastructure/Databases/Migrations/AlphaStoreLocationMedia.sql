BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202155533_AlphaStoreLocationMedia'
)
BEGIN
    ALTER TABLE [Location] ADD [GoogleMapsUrl] nvarchar(2048) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202155533_AlphaStoreLocationMedia'
)
BEGIN
    CREATE TABLE [StoreImageFile] (
        [Id] uniqueidentifier NOT NULL,
        [Contents] varbinary(max) NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_StoreImageFile] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202155533_AlphaStoreLocationMedia'
)
BEGIN
    CREATE TABLE [StoreLocationImage] (
        [Id] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NOT NULL,
        [DisplayOrder] int NOT NULL,
        [FileName] nvarchar(1000) NOT NULL,
        [ContentType] nvarchar(1000) NOT NULL,
        [SizeBytes] bigint NOT NULL,
        [Width] int NOT NULL,
        [Height] int NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_StoreLocationImage] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_StoreLocationImage_Limits] CHECK ([DisplayOrder] BETWEEN 0 AND 7 AND [SizeBytes] BETWEEN 1 AND 5242880 AND [Width] BETWEEN 1 AND 8192 AND [Height] BETWEEN 1 AND 8192 AND CAST([Width] AS bigint) * [Height] <= 16000000 AND [ContentType] IN ('image/jpeg','image/png')),
        CONSTRAINT [FK_StoreLocationImage_Location_StoreId] FOREIGN KEY ([StoreId]) REFERENCES [Location] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StoreLocationImage_StoreImageFile_Id] FOREIGN KEY ([Id]) REFERENCES [StoreImageFile] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202155533_AlphaStoreLocationMedia'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StoreLocationImage_StoreId_DisplayOrder] ON [StoreLocationImage] ([StoreId], [DisplayOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202155533_AlphaStoreLocationMedia'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261202155533_AlphaStoreLocationMedia', N'10.0.14');
END;

COMMIT;
GO


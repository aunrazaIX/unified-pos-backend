BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224650_AlphaCustomers'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Customer]') AND [c].[name] = N'Name');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [Customer] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [Customer] ALTER COLUMN [Name] nvarchar(160) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224650_AlphaCustomers'
)
BEGIN
    ALTER TABLE [Customer] ADD [DeletedOn] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224650_AlphaCustomers'
)
BEGIN
    ALTER TABLE [Customer] ADD [Email] nvarchar(254) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224650_AlphaCustomers'
)
BEGIN
    ALTER TABLE [Customer] ADD [Notes] nvarchar(1000) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224650_AlphaCustomers'
)
BEGIN
    ALTER TABLE [Customer] ADD [Revision] bigint NOT NULL DEFAULT CAST(1 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224650_AlphaCustomers'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [CustomerId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224650_AlphaCustomers'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [CustomerName] nvarchar(160) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224650_AlphaCustomers'
)
BEGIN
    EXEC(N'ALTER TABLE [Customer] ADD CONSTRAINT [CK_Customer_Revision] CHECK ([Revision] > 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224650_AlphaCustomers'
)
BEGIN
    CREATE INDEX [IX_CheckoutDraft_CustomerId] ON [CheckoutDraft] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224650_AlphaCustomers'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD CONSTRAINT [FK_CheckoutDraft_Customer_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customer] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214224650_AlphaCustomers'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214224650_AlphaCustomers', N'10.0.14');
END;

COMMIT;
GO


BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214204107_AlphaTenderRecording'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [ChangeDueCents] bigint NOT NULL DEFAULT CAST(0 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214204107_AlphaTenderRecording'
)
BEGIN
    ALTER TABLE [CheckoutDraft] ADD [PaymentStatus] nvarchar(32) NOT NULL DEFAULT N'not-processed';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214204107_AlphaTenderRecording'
)
BEGIN
    CREATE TABLE [CheckoutTender] (
        [Id] uniqueidentifier NOT NULL,
        [CheckoutDraftId] uniqueidentifier NOT NULL,
        [Sequence] int NOT NULL,
        [Method] nvarchar(16) NOT NULL,
        [AmountCents] bigint NOT NULL,
        [CashReceivedCents] bigint NULL,
        [ChangeCents] bigint NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_CheckoutTender] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_CheckoutTender_Values] CHECK ([Method] IN ('cash','card-external') AND [Sequence] BETWEEN 0 AND 9 AND [AmountCents] BETWEEN 1 AND 10000000000 AND [ChangeCents] >= 0 AND (([Method] = 'cash' AND [CashReceivedCents] = [AmountCents] + [ChangeCents]) OR ([Method] = 'card-external' AND [CashReceivedCents] IS NULL AND [ChangeCents] = 0))),
        CONSTRAINT [FK_CheckoutTender_CheckoutDraft_CheckoutDraftId] FOREIGN KEY ([CheckoutDraftId]) REFERENCES [CheckoutDraft] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214204107_AlphaTenderRecording'
)
BEGIN
    EXEC(N'ALTER TABLE [CheckoutDraft] ADD CONSTRAINT [CK_CheckoutDraft_Payment] CHECK ([PaymentStatus] IN (''not-processed'',''recorded-externally'') AND [ChangeDueCents] BETWEEN 0 AND 10000000000)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214204107_AlphaTenderRecording'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CheckoutTender_CheckoutDraftId_Sequence] ON [CheckoutTender] ([CheckoutDraftId], [Sequence]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261214204107_AlphaTenderRecording'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261214204107_AlphaTenderRecording', N'10.0.14');
END;

COMMIT;
GO


BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225215748_AddOwnerAccess'
)
BEGIN
    ALTER TABLE [Users] ADD [OwnerAccessStatus] nvarchar(20) NOT NULL DEFAULT N'none';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225215748_AddOwnerAccess'
)
BEGIN
    ALTER TABLE [Users] ADD [OwnerRejectionReason] nvarchar(500) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225215748_AddOwnerAccess'
)
BEGIN
    ALTER TABLE [Users] ADD [OwnerRequestCity] nvarchar(80) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225215748_AddOwnerAccess'
)
BEGIN
    ALTER TABLE [Users] ADD [OwnerRequestEstablishmentName] nvarchar(120) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225215748_AddOwnerAccess'
)
BEGIN
    ALTER TABLE [Users] ADD [OwnerRequestPhone] nvarchar(20) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225215748_AddOwnerAccess'
)
BEGIN
    ALTER TABLE [Users] ADD [OwnerRequestPlaceType] nvarchar(20) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225215748_AddOwnerAccess'
)
BEGIN
    ALTER TABLE [Users] ADD [OwnerRequestedAtUtc] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225215748_AddOwnerAccess'
)
BEGIN
    ALTER TABLE [Users] ADD [OwnerReviewedAtUtc] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225215748_AddOwnerAccess'
)
BEGIN
    CREATE INDEX [IX_Users_OwnerAccessStatus] ON [Users] ([OwnerAccessStatus]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225215748_AddOwnerAccess'
)
BEGIN
    UPDATE [Users] SET [OwnerAccessStatus] = N'approved' WHERE [OwnerAccessStatus] <> N'approved' AND EXISTS (SELECT 1 FROM [ParkingLots] WHERE [ParkingLots].[OwnerId] = [Users].[Id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225215748_AddOwnerAccess'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261225215748_AddOwnerAccess', N'8.0.11');
END;
GO

COMMIT;
GO


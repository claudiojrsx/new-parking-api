BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225212503_AddPlaceApproval'
)
BEGIN
    ALTER TABLE [Users] ADD [BlockedAtUtc] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225212503_AddPlaceApproval'
)
BEGIN
    ALTER TABLE [Users] ADD [IsBlocked] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225212503_AddPlaceApproval'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [ApprovalStatus] nvarchar(20) NOT NULL DEFAULT N'approved';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225212503_AddPlaceApproval'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [RejectionReason] nvarchar(500) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225212503_AddPlaceApproval'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [ReviewedAtUtc] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225212503_AddPlaceApproval'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [SubmittedAtUtc] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225212503_AddPlaceApproval'
)
BEGIN
    CREATE INDEX [IX_ParkingLots_ApprovalStatus] ON [ParkingLots] ([ApprovalStatus]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225212503_AddPlaceApproval'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261225212503_AddPlaceApproval', N'8.0.11');
END;
GO

COMMIT;
GO


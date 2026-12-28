BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224182932_AddPlaceTypes'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [Description] nvarchar(600) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224182932_AddPlaceTypes'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [LiveStatus] nvarchar(20) NOT NULL DEFAULT N'unknown';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224182932_AddPlaceTypes'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [LiveStatusUpdatedAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224182932_AddPlaceTypes'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [PriceLevel] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224182932_AddPlaceTypes'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [Tags] nvarchar(500) NOT NULL DEFAULT ('[]');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224182932_AddPlaceTypes'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [Type] nvarchar(20) NOT NULL DEFAULT N'parking';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224182932_AddPlaceTypes'
)
BEGIN
    CREATE INDEX [IX_ParkingLots_Type] ON [ParkingLots] ([Type]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224182932_AddPlaceTypes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261224182932_AddPlaceTypes', N'8.0.11');
END;
GO

COMMIT;
GO


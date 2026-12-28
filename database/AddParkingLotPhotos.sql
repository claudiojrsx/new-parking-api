BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224174247_AddParkingLotPhotos'
)
BEGIN
    CREATE TABLE [ParkingLotPhotos] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [Url] nvarchar(500) NOT NULL,
        [SortOrder] int NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_ParkingLotPhotos] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ParkingLotPhotos_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224174247_AddParkingLotPhotos'
)
BEGIN
    CREATE INDEX [IX_ParkingLotPhotos_ParkingLotId_SortOrder] ON [ParkingLotPhotos] ([ParkingLotId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224174247_AddParkingLotPhotos'
)
BEGIN
    INSERT INTO [ParkingLotPhotos] ([Id], [ParkingLotId], [Url], [SortOrder], [CreatedAtUtc])
    SELECT NEWID(), [Id], [PhotoUrl], 0, SYSUTCDATETIME()
    FROM [ParkingLots]
    WHERE [PhotoUrl] IS NOT NULL AND [PhotoUrl] <> '';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224174247_AddParkingLotPhotos'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261224174247_AddParkingLotPhotos', N'8.0.11');
END;
GO

COMMIT;
GO


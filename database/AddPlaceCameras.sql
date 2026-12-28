BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224200153_AddPlaceCameras'
)
BEGIN
    CREATE TABLE [PlaceCameras] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [StreamUrl] nvarchar(2048) NOT NULL,
        [Kind] nvarchar(20) NOT NULL,
        [IsPublic] bit NOT NULL,
        [SortOrder] int NOT NULL,
        [ConsentAcceptedAt] datetime2 NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_PlaceCameras] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PlaceCameras_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224200153_AddPlaceCameras'
)
BEGIN
    CREATE INDEX [IX_PlaceCameras_ParkingLotId_SortOrder] ON [PlaceCameras] ([ParkingLotId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224200153_AddPlaceCameras'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261224200153_AddPlaceCameras', N'8.0.11');
END;
GO

COMMIT;
GO


BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225231758_AddPlaceEvents'
)
BEGIN
    ALTER TABLE [Users] ADD [NotifyEvents] bit NOT NULL DEFAULT CAST(1 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225231758_AddPlaceEvents'
)
BEGIN
    CREATE TABLE [PlaceEvents] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [Title] nvarchar(120) NOT NULL,
        [Category] nvarchar(20) NOT NULL,
        [Description] nvarchar(500) NULL,
        [Recurrence] nvarchar(20) NOT NULL,
        [EventDate] date NULL,
        [Weekday] int NULL,
        [StartTime] time NOT NULL,
        [EndTime] time NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_PlaceEvents] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PlaceEvents_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225231758_AddPlaceEvents'
)
BEGIN
    CREATE INDEX [IX_PlaceEvents_ParkingLotId_IsActive] ON [PlaceEvents] ([ParkingLotId], [IsActive]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225231758_AddPlaceEvents'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261225231758_AddPlaceEvents', N'8.0.11');
END;
GO

COMMIT;
GO


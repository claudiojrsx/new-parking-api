BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224163105_AddParkingLotEvents'
)
BEGIN
    CREATE TABLE [ParkingLotEvents] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [Type] int NOT NULL,
        [OccurredAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_ParkingLotEvents] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ParkingLotEvents_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224163105_AddParkingLotEvents'
)
BEGIN
    CREATE INDEX [IX_ParkingLotEvents_ParkingLotId_OccurredAtUtc] ON [ParkingLotEvents] ([ParkingLotId], [OccurredAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224163105_AddParkingLotEvents'
)
BEGIN
    CREATE INDEX [IX_ParkingLotEvents_ParkingLotId_Type_OccurredAtUtc] ON [ParkingLotEvents] ([ParkingLotId], [Type], [OccurredAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224163105_AddParkingLotEvents'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261224163105_AddParkingLotEvents', N'8.0.11');
END;
GO

COMMIT;
GO


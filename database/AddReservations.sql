BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227230308_AddReservations'
)
BEGIN
    ALTER TABLE [Users] ADD [NotifyReservations] bit NOT NULL DEFAULT CAST(1 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227230308_AddReservations'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [ReservationCapacity] int NOT NULL DEFAULT 10;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227230308_AddReservations'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [ReservationsEnabled] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227230308_AddReservations'
)
BEGIN
    CREATE TABLE [Reservations] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [StartsAtUtc] datetime2 NOT NULL,
        [EndsAtUtc] datetime2 NOT NULL,
        [PartySize] int NOT NULL,
        [Phone] nvarchar(20) NULL,
        [Note] nvarchar(300) NULL,
        [Status] nvarchar(20) NOT NULL,
        [StatusReason] nvarchar(500) NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        [DecidedAtUtc] datetime2 NULL,
        CONSTRAINT [PK_Reservations] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Reservations_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Reservations_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227230308_AddReservations'
)
BEGIN
    CREATE INDEX [IX_Reservations_ParkingLotId_Status_StartsAtUtc] ON [Reservations] ([ParkingLotId], [Status], [StartsAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227230308_AddReservations'
)
BEGIN
    CREATE INDEX [IX_Reservations_Status_StartsAtUtc] ON [Reservations] ([Status], [StartsAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227230308_AddReservations'
)
BEGIN
    CREATE INDEX [IX_Reservations_UserId_StartsAtUtc] ON [Reservations] ([UserId], [StartsAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227230308_AddReservations'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261227230308_AddReservations', N'8.0.11');
END;
GO

COMMIT;
GO


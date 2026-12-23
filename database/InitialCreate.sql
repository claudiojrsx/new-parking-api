IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220172452_InitialCreate'
)
BEGIN
    CREATE TABLE [Users] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        [Email] nvarchar(180) NOT NULL,
        [PasswordHash] nvarchar(300) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220172452_InitialCreate'
)
BEGIN
    CREATE TABLE [ParkingLots] (
        [Id] uniqueidentifier NOT NULL,
        [OwnerId] uniqueidentifier NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        [Address] nvarchar(250) NOT NULL,
        [Neighborhood] nvarchar(80) NULL,
        [Latitude] float NOT NULL,
        [Longitude] float NOT NULL,
        [Phone] nvarchar(20) NULL,
        [WhatsApp] nvarchar(20) NULL,
        [OpeningHours] nvarchar(120) NULL,
        [PhotoUrl] nvarchar(500) NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ParkingLots] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ParkingLots_Users_OwnerId] FOREIGN KEY ([OwnerId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220172452_InitialCreate'
)
BEGIN
    CREATE TABLE [Availabilities] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [TotalSpots] int NOT NULL,
        [AvailableSpots] int NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Availabilities] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Availabilities_Range] CHECK ([AvailableSpots] >= 0 AND [AvailableSpots] <= [TotalSpots]),
        CONSTRAINT [FK_Availabilities_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220172452_InitialCreate'
)
BEGIN
    CREATE TABLE [PriceTables] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [FirstHour] decimal(10,2) NOT NULL,
        [AdditionalHour] decimal(10,2) NOT NULL,
        [DailyRate] decimal(10,2) NULL,
        [MonthlyRate] decimal(10,2) NULL,
        CONSTRAINT [PK_PriceTables] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PriceTables_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220172452_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Availabilities_ParkingLotId] ON [Availabilities] ([ParkingLotId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220172452_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ParkingLots_Latitude_Longitude] ON [ParkingLots] ([Latitude], [Longitude]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220172452_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ParkingLots_OwnerId] ON [ParkingLots] ([OwnerId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220172452_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PriceTables_ParkingLotId] ON [PriceTables] ([ParkingLotId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220172452_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Users_Email] ON [Users] ([Email]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220172452_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261220172452_InitialCreate', N'8.0.11');
END;
GO

COMMIT;
GO


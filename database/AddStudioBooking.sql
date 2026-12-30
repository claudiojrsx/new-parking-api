BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [Reservations] ADD [ProfessionalId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [Reservations] ADD [ProfessionalName] nvarchar(80) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [Reservations] ADD [ServiceDurationMinutes] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [Reservations] ADD [ServiceId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [Reservations] ADD [ServiceName] nvarchar(80) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [Reservations] ADD [ServicePrice] decimal(10,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [StudioAutoConfirm] bit NOT NULL DEFAULT CAST(1 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [StudioBookingEnabled] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [StudioMinLeadMinutes] int NOT NULL DEFAULT 60;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [StudioSlotStepMinutes] int NOT NULL DEFAULT 30;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [MenuItems] ADD [DurationMinutes] int NOT NULL DEFAULT 30;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    CREATE TABLE [StudioProfessionals] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [PhotoUrl] nvarchar(500) NULL,
        [IsActive] bit NOT NULL,
        [SortOrder] int NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_StudioProfessionals] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StudioProfessionals_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    CREATE TABLE [StudioProfessionalServices] (
        [ProfessionalId] uniqueidentifier NOT NULL,
        [MenuItemId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_StudioProfessionalServices] PRIMARY KEY ([ProfessionalId], [MenuItemId]),
        CONSTRAINT [FK_StudioProfessionalServices_MenuItems_MenuItemId] FOREIGN KEY ([MenuItemId]) REFERENCES [MenuItems] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StudioProfessionalServices_StudioProfessionals_ProfessionalId] FOREIGN KEY ([ProfessionalId]) REFERENCES [StudioProfessionals] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    CREATE TABLE [StudioProfessionalWorkingHours] (
        [Id] uniqueidentifier NOT NULL,
        [ProfessionalId] uniqueidentifier NOT NULL,
        [DayOfWeek] int NOT NULL,
        [OpensAt] time NULL,
        [ClosesAt] time NULL,
        [IsClosed] bit NOT NULL,
        [Is24Hours] bit NOT NULL,
        CONSTRAINT [PK_StudioProfessionalWorkingHours] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StudioProfessionalWorkingHours_StudioProfessionals_ProfessionalId] FOREIGN KEY ([ProfessionalId]) REFERENCES [StudioProfessionals] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    CREATE TABLE [StudioTimeBlocks] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [ProfessionalId] uniqueidentifier NULL,
        [StartsAtUtc] datetime2 NOT NULL,
        [EndsAtUtc] datetime2 NOT NULL,
        [Reason] nvarchar(200) NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_StudioTimeBlocks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StudioTimeBlocks_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_StudioTimeBlocks_StudioProfessionals_ProfessionalId] FOREIGN KEY ([ProfessionalId]) REFERENCES [StudioProfessionals] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    CREATE INDEX [IX_Reservations_ProfessionalId_StartsAtUtc] ON [Reservations] ([ProfessionalId], [StartsAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    CREATE INDEX [IX_Reservations_ServiceId] ON [Reservations] ([ServiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    CREATE INDEX [IX_StudioProfessionals_ParkingLotId_SortOrder] ON [StudioProfessionals] ([ParkingLotId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    CREATE INDEX [IX_StudioProfessionalServices_MenuItemId] ON [StudioProfessionalServices] ([MenuItemId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StudioProfessionalWorkingHours_ProfessionalId_DayOfWeek] ON [StudioProfessionalWorkingHours] ([ProfessionalId], [DayOfWeek]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    CREATE INDEX [IX_StudioTimeBlocks_ParkingLotId_StartsAtUtc] ON [StudioTimeBlocks] ([ParkingLotId], [StartsAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    CREATE INDEX [IX_StudioTimeBlocks_ProfessionalId] ON [StudioTimeBlocks] ([ProfessionalId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [Reservations] ADD CONSTRAINT [FK_Reservations_MenuItems_ServiceId] FOREIGN KEY ([ServiceId]) REFERENCES [MenuItems] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    ALTER TABLE [Reservations] ADD CONSTRAINT [FK_Reservations_StudioProfessionals_ProfessionalId] FOREIGN KEY ([ProfessionalId]) REFERENCES [StudioProfessionals] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230172407_AddStudioBooking'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261230172407_AddStudioBooking', N'8.0.11');
END;
GO

COMMIT;
GO


BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002424_AddStudioBookingMultipleServices'
)
BEGIN
    DECLARE @var0 sysname;
    SELECT @var0 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Reservations]') AND [c].[name] = N'ServiceName');
    IF @var0 IS NOT NULL EXEC(N'ALTER TABLE [Reservations] DROP CONSTRAINT [' + @var0 + '];');
    ALTER TABLE [Reservations] ALTER COLUMN [ServiceName] nvarchar(1000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002424_AddStudioBookingMultipleServices'
)
BEGIN
    CREATE TABLE [ReservationServices] (
        [Id] uniqueidentifier NOT NULL,
        [ReservationId] uniqueidentifier NOT NULL,
        [MenuItemId] uniqueidentifier NULL,
        [ServiceName] nvarchar(80) NOT NULL,
        [DurationMinutes] int NOT NULL,
        [Price] decimal(10,2) NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_ReservationServices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ReservationServices_MenuItems_MenuItemId] FOREIGN KEY ([MenuItemId]) REFERENCES [MenuItems] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ReservationServices_Reservations_ReservationId] FOREIGN KEY ([ReservationId]) REFERENCES [Reservations] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002424_AddStudioBookingMultipleServices'
)
BEGIN
    INSERT INTO [ReservationServices]
        ([Id], [ReservationId], [MenuItemId], [ServiceName],
         [DurationMinutes], [Price], [SortOrder])
    SELECT NEWID(), r.[Id], r.[ServiceId], r.[ServiceName],
           COALESCE(r.[ServiceDurationMinutes], 30),
           COALESCE(r.[ServicePrice], 0), 0
    FROM [Reservations] r
    WHERE r.[ServiceName] IS NOT NULL
      AND NOT EXISTS (
          SELECT 1 FROM [ReservationServices] item
          WHERE item.[ReservationId] = r.[Id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002424_AddStudioBookingMultipleServices'
)
BEGIN
    CREATE INDEX [IX_ReservationServices_MenuItemId] ON [ReservationServices] ([MenuItemId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002424_AddStudioBookingMultipleServices'
)
BEGIN
    CREATE INDEX [IX_ReservationServices_ReservationId_SortOrder] ON [ReservationServices] ([ReservationId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231002424_AddStudioBookingMultipleServices'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261231002424_AddStudioBookingMultipleServices', N'8.0.11');
END;
GO

COMMIT;
GO


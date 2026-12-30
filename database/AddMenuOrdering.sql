BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    ALTER TABLE [PointTransactions] ADD [MenuOrderId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE TABLE [MenuOrders] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [PlaceName] nvarchar(160) NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [TableId] uniqueidentifier NULL,
        [TableName] nvarchar(40) NULL,
        [Status] nvarchar(20) NOT NULL,
        [Note] nvarchar(300) NULL,
        [StatusReason] nvarchar(500) NULL,
        [Total] decimal(12,2) NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        [DecidedAtUtc] datetime2 NULL,
        CONSTRAINT [PK_MenuOrders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MenuOrders_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_MenuOrders_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE TABLE [MenuOrderSettings] (
        [ParkingLotId] uniqueidentifier NOT NULL,
        [Enabled] bit NOT NULL,
        [ValidationMode] nvarchar(20) NOT NULL,
        [CodeHash] nvarchar(128) NULL,
        [CodeExpiresAtUtc] datetime2 NULL,
        [CodeValidHours] int NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_MenuOrderSettings] PRIMARY KEY ([ParkingLotId]),
        CONSTRAINT [FK_MenuOrderSettings_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE TABLE [MenuOrderTables] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [Name] nvarchar(40) NOT NULL,
        [TokenHash] nvarchar(64) NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_MenuOrderTables] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MenuOrderTables_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE TABLE [MenuOrderValidations] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [Method] nvarchar(20) NOT NULL,
        [TableId] uniqueidentifier NULL,
        [TableName] nvarchar(40) NULL,
        [CredentialHash] nvarchar(128) NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [ExpiresAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_MenuOrderValidations] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MenuOrderValidations_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_MenuOrderValidations_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE TABLE [MenuOrderItems] (
        [Id] uniqueidentifier NOT NULL,
        [MenuOrderId] uniqueidentifier NOT NULL,
        [MenuItemId] uniqueidentifier NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [UnitPrice] decimal(10,2) NOT NULL,
        [Quantity] int NOT NULL,
        [Note] nvarchar(200) NULL,
        CONSTRAINT [PK_MenuOrderItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MenuOrderItems_MenuOrders_MenuOrderId] FOREIGN KEY ([MenuOrderId]) REFERENCES [MenuOrders] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_PointTransactions_EarnMenuOrder] ON [PointTransactions] ([MenuOrderId]) WHERE [MenuOrderId] IS NOT NULL AND [Type] = ''earn''');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE INDEX [IX_MenuOrderItems_MenuItemId] ON [MenuOrderItems] ([MenuItemId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE INDEX [IX_MenuOrderItems_MenuOrderId] ON [MenuOrderItems] ([MenuOrderId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE INDEX [IX_MenuOrders_ParkingLotId_Status_CreatedAtUtc] ON [MenuOrders] ([ParkingLotId], [Status], [CreatedAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE INDEX [IX_MenuOrders_UserId_CreatedAtUtc] ON [MenuOrders] ([UserId], [CreatedAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE INDEX [IX_MenuOrders_UserId_ParkingLotId_CreatedAtUtc] ON [MenuOrders] ([UserId], [ParkingLotId], [CreatedAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE INDEX [IX_MenuOrderTables_ParkingLotId_CreatedAtUtc] ON [MenuOrderTables] ([ParkingLotId], [CreatedAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE INDEX [IX_MenuOrderTables_ParkingLotId_TokenHash] ON [MenuOrderTables] ([ParkingLotId], [TokenHash]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE INDEX [IX_MenuOrderValidations_ParkingLotId] ON [MenuOrderValidations] ([ParkingLotId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE INDEX [IX_MenuOrderValidations_TableId] ON [MenuOrderValidations] ([TableId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    CREATE INDEX [IX_MenuOrderValidations_UserId_ParkingLotId_ExpiresAtUtc] ON [MenuOrderValidations] ([UserId], [ParkingLotId], [ExpiresAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230193051_AddMenuOrdering'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261230193051_AddMenuOrdering', N'8.0.11');
END;
GO

COMMIT;
GO


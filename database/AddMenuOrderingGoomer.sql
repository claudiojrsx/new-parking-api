BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrderSettings] ADD [PixKey] nvarchar(77) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrderSettings] ADD [PixMode] nvarchar(20) NOT NULL DEFAULT N'off';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrderSettings] ADD [PixReceiverCity] nvarchar(60) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrderSettings] ADD [PixReceiverName] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrders] ADD [PaymentMethod] nvarchar(20) NOT NULL DEFAULT N'payAtPlace';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrders] ADD [PaymentStatus] nvarchar(30) NOT NULL DEFAULT N'unpaid';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrders] ADD [PixAmount] decimal(12,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrders] ADD [PixKey] nvarchar(77) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrders] ADD [PixReceiverCity] nvarchar(60) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrders] ADD [PixReceiverName] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrders] ADD [PixTxId] nvarchar(25) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrders] ADD [SplitPeople] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrders] ADD [StockSettled] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuOrderItems] ADD [StockDecremented] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    ALTER TABLE [MenuItems] ADD [StockQuantity] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    CREATE TABLE [MenuItemOptionGroups] (
        [Id] uniqueidentifier NOT NULL,
        [MenuItemId] uniqueidentifier NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [Required] bit NOT NULL,
        [MinSelections] int NOT NULL,
        [MaxSelections] int NOT NULL,
        [SortOrder] int NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_MenuItemOptionGroups] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MenuItemOptionGroups_MenuItems_MenuItemId] FOREIGN KEY ([MenuItemId]) REFERENCES [MenuItems] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    CREATE TABLE [MenuOrderItemOptions] (
        [Id] uniqueidentifier NOT NULL,
        [MenuOrderItemId] uniqueidentifier NOT NULL,
        [MenuItemOptionId] uniqueidentifier NOT NULL,
        [GroupName] nvarchar(80) NOT NULL,
        [OptionName] nvarchar(80) NOT NULL,
        [PriceDelta] decimal(10,2) NOT NULL,
        CONSTRAINT [PK_MenuOrderItemOptions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MenuOrderItemOptions_MenuOrderItems_MenuOrderItemId] FOREIGN KEY ([MenuOrderItemId]) REFERENCES [MenuOrderItems] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    CREATE TABLE [MenuOrderSplitParts] (
        [Id] uniqueidentifier NOT NULL,
        [MenuOrderId] uniqueidentifier NOT NULL,
        [Index] int NOT NULL,
        [Amount] decimal(12,2) NOT NULL,
        [PaymentStatus] nvarchar(30) NOT NULL,
        [PixKey] nvarchar(77) NULL,
        [PixReceiverName] nvarchar(100) NULL,
        [PixReceiverCity] nvarchar(60) NULL,
        [PixTxId] nvarchar(25) NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_MenuOrderSplitParts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MenuOrderSplitParts_MenuOrders_MenuOrderId] FOREIGN KEY ([MenuOrderId]) REFERENCES [MenuOrders] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    CREATE TABLE [MenuItemOptions] (
        [Id] uniqueidentifier NOT NULL,
        [GroupId] uniqueidentifier NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [PriceDelta] decimal(10,2) NOT NULL,
        [IsAvailable] bit NOT NULL,
        [SortOrder] int NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_MenuItemOptions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_MenuItemOptions_MenuItemOptionGroups_GroupId] FOREIGN KEY ([GroupId]) REFERENCES [MenuItemOptionGroups] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    CREATE INDEX [IX_MenuItemOptionGroups_MenuItemId_SortOrder] ON [MenuItemOptionGroups] ([MenuItemId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    CREATE INDEX [IX_MenuItemOptions_GroupId_SortOrder] ON [MenuItemOptions] ([GroupId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    CREATE INDEX [IX_MenuOrderItemOptions_MenuOrderItemId] ON [MenuOrderItemOptions] ([MenuOrderItemId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    CREATE UNIQUE INDEX [IX_MenuOrderSplitParts_MenuOrderId_Index] ON [MenuOrderSplitParts] ([MenuOrderId], [Index]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261230202559_AddMenuOrderingGoomer'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261230202559_AddMenuOrderingGoomer', N'8.0.11');
END;
GO

COMMIT;
GO


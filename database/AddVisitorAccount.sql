BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    ALTER TABLE [Reviews] ADD [UserId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    ALTER TABLE [CouponClaims] ADD [UserId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    CREATE TABLE [UserFavorites] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_UserFavorites] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_UserFavorites_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_UserFavorites_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Reviews_ParkingLotId_UserId] ON [Reviews] ([ParkingLotId], [UserId]) WHERE [UserId] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    CREATE INDEX [IX_Reviews_UserId] ON [Reviews] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_CouponClaims_CampaignId_UserId] ON [CouponClaims] ([CampaignId], [UserId]) WHERE [UserId] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    CREATE INDEX [IX_CouponClaims_UserId] ON [CouponClaims] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    CREATE INDEX [IX_UserFavorites_ParkingLotId] ON [UserFavorites] ([ParkingLotId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    CREATE UNIQUE INDEX [IX_UserFavorites_UserId_ParkingLotId] ON [UserFavorites] ([UserId], [ParkingLotId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    ALTER TABLE [CouponClaims] ADD CONSTRAINT [FK_CouponClaims_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE SET NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    ALTER TABLE [Reviews] ADD CONSTRAINT [FK_Reviews_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE SET NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225205253_AddVisitorAccount'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261225205253_AddVisitorAccount', N'8.0.11');
END;
GO

COMMIT;
GO


BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225222941_AddNotifications'
)
BEGIN
    ALTER TABLE [Users] ADD [NotifyCoupons] bit NOT NULL DEFAULT CAST(1 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225222941_AddNotifications'
)
BEGIN
    ALTER TABLE [Users] ADD [NotifyDecisions] bit NOT NULL DEFAULT CAST(1 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225222941_AddNotifications'
)
BEGIN
    ALTER TABLE [Users] ADD [NotifyMovement] bit NOT NULL DEFAULT CAST(1 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225222941_AddNotifications'
)
BEGIN
    CREATE TABLE [UserNotifications] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Type] nvarchar(40) NOT NULL,
        [Category] nvarchar(20) NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Body] nvarchar(1000) NOT NULL,
        [LinkUrl] nvarchar(200) NOT NULL,
        [PlaceId] uniqueidentifier NULL,
        [DedupeKey] nvarchar(120) NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [ReadAtUtc] datetime2 NULL,
        CONSTRAINT [PK_UserNotifications] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_UserNotifications_ParkingLots_PlaceId] FOREIGN KEY ([PlaceId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_UserNotifications_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225222941_AddNotifications'
)
BEGIN
    CREATE INDEX [IX_UserNotifications_PlaceId] ON [UserNotifications] ([PlaceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225222941_AddNotifications'
)
BEGIN
    CREATE INDEX [IX_UserNotifications_UserId_CreatedAtUtc] ON [UserNotifications] ([UserId], [CreatedAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225222941_AddNotifications'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_UserNotifications_UserId_DedupeKey] ON [UserNotifications] ([UserId], [DedupeKey]) WHERE [DedupeKey] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225222941_AddNotifications'
)
BEGIN
    CREATE INDEX [IX_UserNotifications_UserId_ReadAtUtc] ON [UserNotifications] ([UserId], [ReadAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225222941_AddNotifications'
)
BEGIN
    CREATE INDEX [IX_UserNotifications_UserId_Type_PlaceId_CreatedAtUtc] ON [UserNotifications] ([UserId], [Type], [PlaceId], [CreatedAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225222941_AddNotifications'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261225222941_AddNotifications', N'8.0.11');
END;
GO

COMMIT;
GO


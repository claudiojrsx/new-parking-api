BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228185027_AddPushSubscriptions'
)
BEGIN
    CREATE TABLE [PushSubscriptions] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Endpoint] nvarchar(2048) NOT NULL,
        [EndpointHash] nvarchar(64) NOT NULL,
        [P256dh] nvarchar(256) NOT NULL,
        [Auth] nvarchar(128) NOT NULL,
        [UserAgent] nvarchar(256) NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [LastUsedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_PushSubscriptions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PushSubscriptions_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228185027_AddPushSubscriptions'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PushSubscriptions_EndpointHash] ON [PushSubscriptions] ([EndpointHash]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228185027_AddPushSubscriptions'
)
BEGIN
    CREATE INDEX [IX_PushSubscriptions_UserId_LastUsedAtUtc] ON [PushSubscriptions] ([UserId], [LastUsedAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228185027_AddPushSubscriptions'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261228185027_AddPushSubscriptions', N'8.0.11');
END;
GO

COMMIT;
GO


BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224170638_AddReviews'
)
BEGIN
    CREATE TABLE [Reviews] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [Rating] int NOT NULL,
        [AuthorName] nvarchar(40) NOT NULL,
        [Comment] nvarchar(500) NULL,
        [ReviewerTokenHash] nvarchar(64) NOT NULL,
        [IsHidden] bit NOT NULL,
        [OwnerResponse] nvarchar(500) NULL,
        [OwnerRespondedAtUtc] datetime2 NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_Reviews] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Reviews_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224170638_AddReviews'
)
BEGIN
    CREATE INDEX [IX_Reviews_ParkingLotId_IsHidden_CreatedAtUtc] ON [Reviews] ([ParkingLotId], [IsHidden], [CreatedAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224170638_AddReviews'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Reviews_ParkingLotId_ReviewerTokenHash] ON [Reviews] ([ParkingLotId], [ReviewerTokenHash]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224170638_AddReviews'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261224170638_AddReviews', N'8.0.11');
END;
GO

COMMIT;
GO


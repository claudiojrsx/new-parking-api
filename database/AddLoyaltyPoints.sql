BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227213128_AddLoyaltyPoints'
)
BEGIN
    ALTER TABLE [Users] ADD [NotifyPoints] bit NOT NULL DEFAULT CAST(1 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227213128_AddLoyaltyPoints'
)
BEGIN
    ALTER TABLE [Users] ADD [PointsBalance] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227213128_AddLoyaltyPoints'
)
BEGIN
    ALTER TABLE [CouponCampaigns] ADD [PointsCost] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227213128_AddLoyaltyPoints'
)
BEGIN
    CREATE TABLE [PointTransactions] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Type] nvarchar(20) NOT NULL,
        [Points] int NOT NULL,
        [Description] nvarchar(300) NOT NULL,
        [PlaceId] uniqueidentifier NULL,
        [PlaceName] nvarchar(160) NULL,
        [CampaignId] uniqueidentifier NULL,
        [CouponClaimId] uniqueidentifier NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_PointTransactions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PointTransactions_CouponClaims_CouponClaimId] FOREIGN KEY ([CouponClaimId]) REFERENCES [CouponClaims] ([Id]) ON DELETE SET NULL,
        CONSTRAINT [FK_PointTransactions_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227213128_AddLoyaltyPoints'
)
BEGIN
    EXEC(N'ALTER TABLE [Users] ADD CONSTRAINT [CK_Users_PointsBalance_NonNegative] CHECK ([PointsBalance] >= 0)');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227213128_AddLoyaltyPoints'
)
BEGIN
    CREATE INDEX [IX_CouponCampaigns_PointsCost_IsActive_EndsAtUtc] ON [CouponCampaigns] ([PointsCost], [IsActive], [EndsAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227213128_AddLoyaltyPoints'
)
BEGIN
    CREATE INDEX [IX_PointTransactions_CampaignId_Type] ON [PointTransactions] ([CampaignId], [Type]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227213128_AddLoyaltyPoints'
)
BEGIN
    CREATE INDEX [IX_PointTransactions_UserId_CreatedAtUtc] ON [PointTransactions] ([UserId], [CreatedAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227213128_AddLoyaltyPoints'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_PointTransactions_EarnClaim] ON [PointTransactions] ([CouponClaimId]) WHERE [CouponClaimId] IS NOT NULL AND [Type] = ''earn''');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227213128_AddLoyaltyPoints'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_PointTransactions_SpendClaim] ON [PointTransactions] ([CouponClaimId]) WHERE [CouponClaimId] IS NOT NULL AND [Type] = ''spend''');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261227213128_AddLoyaltyPoints'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261227213128_AddLoyaltyPoints', N'8.0.11');
END;
GO

COMMIT;
GO


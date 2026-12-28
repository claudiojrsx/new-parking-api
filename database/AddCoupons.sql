BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225201748_AddCoupons'
)
BEGIN
    CREATE TABLE [CouponCampaigns] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [Title] nvarchar(80) NOT NULL,
        [Description] nvarchar(300) NULL,
        [StartsAtUtc] datetime2 NULL,
        [EndsAtUtc] datetime2 NOT NULL,
        [UsageLimit] int NULL,
        [IsActive] bit NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        [UpdatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_CouponCampaigns] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CouponCampaigns_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225201748_AddCoupons'
)
BEGIN
    CREATE TABLE [CouponClaims] (
        [Id] uniqueidentifier NOT NULL,
        [CampaignId] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [Code] nvarchar(14) NOT NULL,
        [DeviceTokenHash] nvarchar(64) NOT NULL,
        [ClaimedAtUtc] datetime2 NOT NULL,
        [RedeemedAtUtc] datetime2 NULL,
        CONSTRAINT [PK_CouponClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CouponClaims_CouponCampaigns_CampaignId] FOREIGN KEY ([CampaignId]) REFERENCES [CouponCampaigns] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_CouponClaims_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225201748_AddCoupons'
)
BEGIN
    CREATE INDEX [IX_CouponCampaigns_ParkingLotId_IsActive_EndsAtUtc] ON [CouponCampaigns] ([ParkingLotId], [IsActive], [EndsAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225201748_AddCoupons'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CouponClaims_CampaignId_DeviceTokenHash] ON [CouponClaims] ([CampaignId], [DeviceTokenHash]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225201748_AddCoupons'
)
BEGIN
    CREATE INDEX [IX_CouponClaims_CampaignId_RedeemedAtUtc] ON [CouponClaims] ([CampaignId], [RedeemedAtUtc]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225201748_AddCoupons'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CouponClaims_Code] ON [CouponClaims] ([Code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225201748_AddCoupons'
)
BEGIN
    CREATE INDEX [IX_CouponClaims_ParkingLotId] ON [CouponClaims] ([ParkingLotId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261225201748_AddCoupons'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261225201748_AddCoupons', N'8.0.11');
END;
GO

COMMIT;
GO


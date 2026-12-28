START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225201800_AddCoupons') THEN
    CREATE TABLE "CouponCampaigns" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Title" character varying(80) NOT NULL,
        "Description" character varying(300),
        "StartsAtUtc" timestamp with time zone,
        "EndsAtUtc" timestamp with time zone NOT NULL,
        "UsageLimit" integer,
        "IsActive" boolean NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_CouponCampaigns" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_CouponCampaigns_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225201800_AddCoupons') THEN
    CREATE TABLE "CouponClaims" (
        "Id" uuid NOT NULL,
        "CampaignId" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Code" character varying(14) NOT NULL,
        "DeviceTokenHash" character varying(64) NOT NULL,
        "ClaimedAtUtc" timestamp with time zone NOT NULL,
        "RedeemedAtUtc" timestamp with time zone,
        CONSTRAINT "PK_CouponClaims" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_CouponClaims_CouponCampaigns_CampaignId" FOREIGN KEY ("CampaignId") REFERENCES "CouponCampaigns" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_CouponClaims_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225201800_AddCoupons') THEN
    CREATE INDEX "IX_CouponCampaigns_ParkingLotId_IsActive_EndsAtUtc" ON "CouponCampaigns" ("ParkingLotId", "IsActive", "EndsAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225201800_AddCoupons') THEN
    CREATE UNIQUE INDEX "IX_CouponClaims_CampaignId_DeviceTokenHash" ON "CouponClaims" ("CampaignId", "DeviceTokenHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225201800_AddCoupons') THEN
    CREATE INDEX "IX_CouponClaims_CampaignId_RedeemedAtUtc" ON "CouponClaims" ("CampaignId", "RedeemedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225201800_AddCoupons') THEN
    CREATE UNIQUE INDEX "IX_CouponClaims_Code" ON "CouponClaims" ("Code");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225201800_AddCoupons') THEN
    CREATE INDEX "IX_CouponClaims_ParkingLotId" ON "CouponClaims" ("ParkingLotId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225201800_AddCoupons') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261225201800_AddCoupons', '8.0.11');
    END IF;
END $EF$;
COMMIT;


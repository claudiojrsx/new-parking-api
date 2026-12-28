START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227213220_AddLoyaltyPoints') THEN
    ALTER TABLE "Users" ADD "NotifyPoints" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227213220_AddLoyaltyPoints') THEN
    ALTER TABLE "Users" ADD "PointsBalance" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227213220_AddLoyaltyPoints') THEN
    ALTER TABLE "CouponCampaigns" ADD "PointsCost" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227213220_AddLoyaltyPoints') THEN
    CREATE TABLE "PointTransactions" (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "Type" character varying(20) NOT NULL,
        "Points" integer NOT NULL,
        "Description" character varying(300) NOT NULL,
        "PlaceId" uuid,
        "PlaceName" character varying(160),
        "CampaignId" uuid,
        "CouponClaimId" uuid,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_PointTransactions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_PointTransactions_CouponClaims_CouponClaimId" FOREIGN KEY ("CouponClaimId") REFERENCES "CouponClaims" ("Id") ON DELETE SET NULL,
        CONSTRAINT "FK_PointTransactions_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227213220_AddLoyaltyPoints') THEN
    ALTER TABLE "Users" ADD CONSTRAINT "CK_Users_PointsBalance_NonNegative" CHECK ("PointsBalance" >= 0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227213220_AddLoyaltyPoints') THEN
    CREATE INDEX "IX_CouponCampaigns_PointsCost_IsActive_EndsAtUtc" ON "CouponCampaigns" ("PointsCost", "IsActive", "EndsAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227213220_AddLoyaltyPoints') THEN
    CREATE INDEX "IX_PointTransactions_CampaignId_Type" ON "PointTransactions" ("CampaignId", "Type");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227213220_AddLoyaltyPoints') THEN
    CREATE INDEX "IX_PointTransactions_UserId_CreatedAtUtc" ON "PointTransactions" ("UserId", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227213220_AddLoyaltyPoints') THEN
    CREATE UNIQUE INDEX "UX_PointTransactions_EarnClaim" ON "PointTransactions" ("CouponClaimId") WHERE "CouponClaimId" IS NOT NULL AND "Type" = 'earn';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227213220_AddLoyaltyPoints') THEN
    CREATE UNIQUE INDEX "UX_PointTransactions_SpendClaim" ON "PointTransactions" ("CouponClaimId") WHERE "CouponClaimId" IS NOT NULL AND "Type" = 'spend';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227213220_AddLoyaltyPoints') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227213220_AddLoyaltyPoints', '8.0.11');
    END IF;
END $EF$;
COMMIT;


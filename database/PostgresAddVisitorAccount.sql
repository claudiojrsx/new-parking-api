START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    ALTER TABLE "Reviews" ADD "UserId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    ALTER TABLE "CouponClaims" ADD "UserId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    CREATE TABLE "UserFavorites" (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_UserFavorites" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_UserFavorites_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_UserFavorites_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    CREATE UNIQUE INDEX "IX_Reviews_ParkingLotId_UserId" ON "Reviews" ("ParkingLotId", "UserId") WHERE "UserId" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    CREATE INDEX "IX_Reviews_UserId" ON "Reviews" ("UserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    CREATE UNIQUE INDEX "IX_CouponClaims_CampaignId_UserId" ON "CouponClaims" ("CampaignId", "UserId") WHERE "UserId" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    CREATE INDEX "IX_CouponClaims_UserId" ON "CouponClaims" ("UserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    CREATE INDEX "IX_UserFavorites_ParkingLotId" ON "UserFavorites" ("ParkingLotId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    CREATE UNIQUE INDEX "IX_UserFavorites_UserId_ParkingLotId" ON "UserFavorites" ("UserId", "ParkingLotId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    ALTER TABLE "CouponClaims" ADD CONSTRAINT "FK_CouponClaims_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE SET NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    ALTER TABLE "Reviews" ADD CONSTRAINT "FK_Reviews_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE SET NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225205312_AddVisitorAccount') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261225205312_AddVisitorAccount', '8.0.11');
    END IF;
END $EF$;
COMMIT;


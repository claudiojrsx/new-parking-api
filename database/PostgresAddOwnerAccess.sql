START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225215805_AddOwnerAccess') THEN
    ALTER TABLE "Users" ADD "OwnerAccessStatus" character varying(20) NOT NULL DEFAULT 'none';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225215805_AddOwnerAccess') THEN
    ALTER TABLE "Users" ADD "OwnerRejectionReason" character varying(500);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225215805_AddOwnerAccess') THEN
    ALTER TABLE "Users" ADD "OwnerRequestCity" character varying(80);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225215805_AddOwnerAccess') THEN
    ALTER TABLE "Users" ADD "OwnerRequestEstablishmentName" character varying(120);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225215805_AddOwnerAccess') THEN
    ALTER TABLE "Users" ADD "OwnerRequestPhone" character varying(20);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225215805_AddOwnerAccess') THEN
    ALTER TABLE "Users" ADD "OwnerRequestPlaceType" character varying(20);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225215805_AddOwnerAccess') THEN
    ALTER TABLE "Users" ADD "OwnerRequestedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225215805_AddOwnerAccess') THEN
    ALTER TABLE "Users" ADD "OwnerReviewedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225215805_AddOwnerAccess') THEN
    CREATE INDEX "IX_Users_OwnerAccessStatus" ON "Users" ("OwnerAccessStatus");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225215805_AddOwnerAccess') THEN
    UPDATE "Users" SET "OwnerAccessStatus" = 'approved' WHERE "OwnerAccessStatus" <> 'approved' AND EXISTS (SELECT 1 FROM "ParkingLots" WHERE "ParkingLots"."OwnerId" = "Users"."Id");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225215805_AddOwnerAccess') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261225215805_AddOwnerAccess', '8.0.11');
    END IF;
END $EF$;
COMMIT;


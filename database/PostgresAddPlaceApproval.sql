START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225212518_AddPlaceApproval') THEN
    ALTER TABLE "Users" ADD "BlockedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225212518_AddPlaceApproval') THEN
    ALTER TABLE "Users" ADD "IsBlocked" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225212518_AddPlaceApproval') THEN
    ALTER TABLE "ParkingLots" ADD "ApprovalStatus" character varying(20) NOT NULL DEFAULT 'approved';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225212518_AddPlaceApproval') THEN
    ALTER TABLE "ParkingLots" ADD "RejectionReason" character varying(500);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225212518_AddPlaceApproval') THEN
    ALTER TABLE "ParkingLots" ADD "ReviewedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225212518_AddPlaceApproval') THEN
    ALTER TABLE "ParkingLots" ADD "SubmittedAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225212518_AddPlaceApproval') THEN
    CREATE INDEX "IX_ParkingLots_ApprovalStatus" ON "ParkingLots" ("ApprovalStatus");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225212518_AddPlaceApproval') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261225212518_AddPlaceApproval', '8.0.11');
    END IF;
END $EF$;
COMMIT;


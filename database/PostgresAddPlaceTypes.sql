START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224182943_AddPlaceTypes') THEN
    ALTER TABLE "ParkingLots" ADD "Description" character varying(600);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224182943_AddPlaceTypes') THEN
    ALTER TABLE "ParkingLots" ADD "LiveStatus" character varying(20) NOT NULL DEFAULT 'unknown';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224182943_AddPlaceTypes') THEN
    ALTER TABLE "ParkingLots" ADD "LiveStatusUpdatedAt" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224182943_AddPlaceTypes') THEN
    ALTER TABLE "ParkingLots" ADD "PriceLevel" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224182943_AddPlaceTypes') THEN
    ALTER TABLE "ParkingLots" ADD "Tags" character varying(500) NOT NULL DEFAULT ('[]');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224182943_AddPlaceTypes') THEN
    ALTER TABLE "ParkingLots" ADD "Type" character varying(20) NOT NULL DEFAULT 'parking';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224182943_AddPlaceTypes') THEN
    CREATE INDEX "IX_ParkingLots_Type" ON "ParkingLots" ("Type");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224182943_AddPlaceTypes') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224182943_AddPlaceTypes', '8.0.11');
    END IF;
END $EF$;
COMMIT;


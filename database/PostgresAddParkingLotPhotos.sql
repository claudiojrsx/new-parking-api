START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224174258_AddParkingLotPhotos') THEN
    CREATE TABLE "ParkingLotPhotos" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Url" character varying(500) NOT NULL,
        "SortOrder" integer NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ParkingLotPhotos" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_ParkingLotPhotos_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224174258_AddParkingLotPhotos') THEN
    CREATE INDEX "IX_ParkingLotPhotos_ParkingLotId_SortOrder" ON "ParkingLotPhotos" ("ParkingLotId", "SortOrder");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224174258_AddParkingLotPhotos') THEN
    INSERT INTO "ParkingLotPhotos" ("Id", "ParkingLotId", "Url", "SortOrder", "CreatedAtUtc")
    SELECT gen_random_uuid(), "Id", "PhotoUrl", 0, CURRENT_TIMESTAMP
    FROM "ParkingLots"
    WHERE "PhotoUrl" IS NOT NULL AND "PhotoUrl" <> '';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224174258_AddParkingLotPhotos') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224174258_AddParkingLotPhotos', '8.0.11');
    END IF;
END $EF$;
COMMIT;


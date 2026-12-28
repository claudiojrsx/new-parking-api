START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224200225_AddPlaceCameras') THEN
    CREATE TABLE "PlaceCameras" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Name" character varying(80) NOT NULL,
        "StreamUrl" character varying(2048) NOT NULL,
        "Kind" character varying(20) NOT NULL,
        "IsPublic" boolean NOT NULL,
        "SortOrder" integer NOT NULL,
        "ConsentAcceptedAt" timestamp with time zone,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_PlaceCameras" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_PlaceCameras_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224200225_AddPlaceCameras') THEN
    CREATE INDEX "IX_PlaceCameras_ParkingLotId_SortOrder" ON "PlaceCameras" ("ParkingLotId", "SortOrder");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224200225_AddPlaceCameras') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224200225_AddPlaceCameras', '8.0.11');
    END IF;
END $EF$;
COMMIT;


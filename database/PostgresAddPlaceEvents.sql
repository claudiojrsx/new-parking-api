START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225231814_AddPlaceEvents') THEN
    ALTER TABLE "Users" ADD "NotifyEvents" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225231814_AddPlaceEvents') THEN
    CREATE TABLE "PlaceEvents" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Title" character varying(120) NOT NULL,
        "Category" character varying(20) NOT NULL,
        "Description" character varying(500),
        "Recurrence" character varying(20) NOT NULL,
        "EventDate" date,
        "Weekday" integer,
        "StartTime" time without time zone NOT NULL,
        "EndTime" time without time zone NOT NULL,
        "IsActive" boolean NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_PlaceEvents" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_PlaceEvents_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225231814_AddPlaceEvents') THEN
    CREATE INDEX "IX_PlaceEvents_ParkingLotId_IsActive" ON "PlaceEvents" ("ParkingLotId", "IsActive");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225231814_AddPlaceEvents') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261225231814_AddPlaceEvents', '8.0.11');
    END IF;
END $EF$;
COMMIT;


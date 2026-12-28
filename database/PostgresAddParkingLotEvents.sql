START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224163115_AddParkingLotEvents') THEN
    CREATE TABLE "ParkingLotEvents" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Type" integer NOT NULL,
        "OccurredAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ParkingLotEvents" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_ParkingLotEvents_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224163115_AddParkingLotEvents') THEN
    CREATE INDEX "IX_ParkingLotEvents_ParkingLotId_OccurredAtUtc" ON "ParkingLotEvents" ("ParkingLotId", "OccurredAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224163115_AddParkingLotEvents') THEN
    CREATE INDEX "IX_ParkingLotEvents_ParkingLotId_Type_OccurredAtUtc" ON "ParkingLotEvents" ("ParkingLotId", "Type", "OccurredAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224163115_AddParkingLotEvents') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224163115_AddParkingLotEvents', '8.0.11');
    END IF;
END $EF$;
COMMIT;


START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230342_AddReservations') THEN
    ALTER TABLE "Users" ADD "NotifyReservations" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230342_AddReservations') THEN
    ALTER TABLE "ParkingLots" ADD "ReservationCapacity" integer NOT NULL DEFAULT 10;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230342_AddReservations') THEN
    ALTER TABLE "ParkingLots" ADD "ReservationsEnabled" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230342_AddReservations') THEN
    CREATE TABLE "Reservations" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "StartsAtUtc" timestamp with time zone NOT NULL,
        "EndsAtUtc" timestamp with time zone NOT NULL,
        "PartySize" integer NOT NULL,
        "Phone" character varying(20),
        "Note" character varying(300),
        "Status" character varying(20) NOT NULL,
        "StatusReason" character varying(500),
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        "DecidedAtUtc" timestamp with time zone,
        CONSTRAINT "PK_Reservations" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Reservations_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_Reservations_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230342_AddReservations') THEN
    CREATE INDEX "IX_Reservations_ParkingLotId_Status_StartsAtUtc" ON "Reservations" ("ParkingLotId", "Status", "StartsAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230342_AddReservations') THEN
    CREATE INDEX "IX_Reservations_Status_StartsAtUtc" ON "Reservations" ("Status", "StartsAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230342_AddReservations') THEN
    CREATE INDEX "IX_Reservations_UserId_StartsAtUtc" ON "Reservations" ("UserId", "StartsAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261227230342_AddReservations') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261227230342_AddReservations', '8.0.11');
    END IF;
END $EF$;
COMMIT;


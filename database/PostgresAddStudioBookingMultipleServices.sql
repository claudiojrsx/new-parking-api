START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231002448_AddStudioBookingMultipleServices') THEN
    ALTER TABLE "Reservations" ALTER COLUMN "ServiceName" TYPE character varying(1000);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231002448_AddStudioBookingMultipleServices') THEN
    CREATE TABLE "ReservationServices" (
        "Id" uuid NOT NULL,
        "ReservationId" uuid NOT NULL,
        "MenuItemId" uuid,
        "ServiceName" character varying(80) NOT NULL,
        "DurationMinutes" integer NOT NULL,
        "Price" numeric(10,2) NOT NULL,
        "SortOrder" integer NOT NULL,
        CONSTRAINT "PK_ReservationServices" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_ReservationServices_MenuItems_MenuItemId" FOREIGN KEY ("MenuItemId") REFERENCES "MenuItems" ("Id") ON DELETE SET NULL,
        CONSTRAINT "FK_ReservationServices_Reservations_ReservationId" FOREIGN KEY ("ReservationId") REFERENCES "Reservations" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231002448_AddStudioBookingMultipleServices') THEN
    INSERT INTO "ReservationServices"
        ("Id", "ReservationId", "MenuItemId", "ServiceName",
         "DurationMinutes", "Price", "SortOrder")
    SELECT gen_random_uuid(), r."Id", r."ServiceId",
           r."ServiceName",
           COALESCE(r."ServiceDurationMinutes", 30),
           COALESCE(r."ServicePrice", 0), 0
    FROM "Reservations" r
    WHERE r."ServiceName" IS NOT NULL
      AND NOT EXISTS (
          SELECT 1 FROM "ReservationServices" item
          WHERE item."ReservationId" = r."Id");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231002448_AddStudioBookingMultipleServices') THEN
    CREATE INDEX "IX_ReservationServices_MenuItemId" ON "ReservationServices" ("MenuItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231002448_AddStudioBookingMultipleServices') THEN
    CREATE INDEX "IX_ReservationServices_ReservationId_SortOrder" ON "ReservationServices" ("ReservationId", "SortOrder");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261231002448_AddStudioBookingMultipleServices') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261231002448_AddStudioBookingMultipleServices', '8.0.11');
    END IF;
END $EF$;
COMMIT;


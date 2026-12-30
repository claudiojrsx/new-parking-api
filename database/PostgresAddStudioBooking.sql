START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "Reservations" ADD "ProfessionalId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "Reservations" ADD "ProfessionalName" character varying(80);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "Reservations" ADD "ServiceDurationMinutes" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "Reservations" ADD "ServiceId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "Reservations" ADD "ServiceName" character varying(80);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "Reservations" ADD "ServicePrice" numeric(10,2);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "ParkingLots" ADD "StudioAutoConfirm" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "ParkingLots" ADD "StudioBookingEnabled" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "ParkingLots" ADD "StudioMinLeadMinutes" integer NOT NULL DEFAULT 60;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "ParkingLots" ADD "StudioSlotStepMinutes" integer NOT NULL DEFAULT 30;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "MenuItems" ADD "DurationMinutes" integer NOT NULL DEFAULT 30;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    CREATE TABLE "StudioProfessionals" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Name" character varying(80) NOT NULL,
        "PhotoUrl" character varying(500),
        "IsActive" boolean NOT NULL,
        "SortOrder" integer NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_StudioProfessionals" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_StudioProfessionals_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    CREATE TABLE "StudioProfessionalServices" (
        "ProfessionalId" uuid NOT NULL,
        "MenuItemId" uuid NOT NULL,
        CONSTRAINT "PK_StudioProfessionalServices" PRIMARY KEY ("ProfessionalId", "MenuItemId"),
        CONSTRAINT "FK_StudioProfessionalServices_MenuItems_MenuItemId" FOREIGN KEY ("MenuItemId") REFERENCES "MenuItems" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_StudioProfessionalServices_StudioProfessionals_Professional~" FOREIGN KEY ("ProfessionalId") REFERENCES "StudioProfessionals" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    CREATE TABLE "StudioProfessionalWorkingHours" (
        "Id" uuid NOT NULL,
        "ProfessionalId" uuid NOT NULL,
        "DayOfWeek" integer NOT NULL,
        "OpensAt" time without time zone,
        "ClosesAt" time without time zone,
        "IsClosed" boolean NOT NULL,
        "Is24Hours" boolean NOT NULL,
        CONSTRAINT "PK_StudioProfessionalWorkingHours" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_StudioProfessionalWorkingHours_StudioProfessionals_Professi~" FOREIGN KEY ("ProfessionalId") REFERENCES "StudioProfessionals" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    CREATE TABLE "StudioTimeBlocks" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "ProfessionalId" uuid,
        "StartsAtUtc" timestamp with time zone NOT NULL,
        "EndsAtUtc" timestamp with time zone NOT NULL,
        "Reason" character varying(200),
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_StudioTimeBlocks" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_StudioTimeBlocks_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_StudioTimeBlocks_StudioProfessionals_ProfessionalId" FOREIGN KEY ("ProfessionalId") REFERENCES "StudioProfessionals" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    CREATE INDEX "IX_Reservations_ProfessionalId_StartsAtUtc" ON "Reservations" ("ProfessionalId", "StartsAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    CREATE INDEX "IX_Reservations_ServiceId" ON "Reservations" ("ServiceId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    CREATE INDEX "IX_StudioProfessionals_ParkingLotId_SortOrder" ON "StudioProfessionals" ("ParkingLotId", "SortOrder");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    CREATE INDEX "IX_StudioProfessionalServices_MenuItemId" ON "StudioProfessionalServices" ("MenuItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    CREATE UNIQUE INDEX "IX_StudioProfessionalWorkingHours_ProfessionalId_DayOfWeek" ON "StudioProfessionalWorkingHours" ("ProfessionalId", "DayOfWeek");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    CREATE INDEX "IX_StudioTimeBlocks_ParkingLotId_StartsAtUtc" ON "StudioTimeBlocks" ("ParkingLotId", "StartsAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    CREATE INDEX "IX_StudioTimeBlocks_ProfessionalId" ON "StudioTimeBlocks" ("ProfessionalId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "Reservations" ADD CONSTRAINT "FK_Reservations_MenuItems_ServiceId" FOREIGN KEY ("ServiceId") REFERENCES "MenuItems" ("Id") ON DELETE SET NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    ALTER TABLE "Reservations" ADD CONSTRAINT "FK_Reservations_StudioProfessionals_ProfessionalId" FOREIGN KEY ("ProfessionalId") REFERENCES "StudioProfessionals" ("Id") ON DELETE SET NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230172436_AddStudioBooking') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261230172436_AddStudioBooking', '8.0.11');
    END IF;
END $EF$;
COMMIT;


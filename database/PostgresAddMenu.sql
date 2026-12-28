START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224193513_AddMenu') THEN
    CREATE TABLE "MenuCategories" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Name" character varying(80) NOT NULL,
        "SortOrder" integer NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_MenuCategories" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MenuCategories_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224193513_AddMenu') THEN
    CREATE TABLE "MenuItems" (
        "Id" uuid NOT NULL,
        "CategoryId" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Name" character varying(80) NOT NULL,
        "Description" character varying(300),
        "Price" numeric(10,2) NOT NULL,
        "IsAvailable" boolean NOT NULL,
        "IsFeatured" boolean NOT NULL,
        "SortOrder" integer NOT NULL,
        "PhotoUrl" character varying(500),
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_MenuItems" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MenuItems_MenuCategories_CategoryId" FOREIGN KEY ("CategoryId") REFERENCES "MenuCategories" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_MenuItems_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224193513_AddMenu') THEN
    CREATE INDEX "IX_MenuCategories_ParkingLotId_SortOrder" ON "MenuCategories" ("ParkingLotId", "SortOrder");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224193513_AddMenu') THEN
    CREATE INDEX "IX_MenuItems_CategoryId_SortOrder" ON "MenuItems" ("CategoryId", "SortOrder");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224193513_AddMenu') THEN
    CREATE INDEX "IX_MenuItems_ParkingLotId" ON "MenuItems" ("ParkingLotId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224193513_AddMenu') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224193513_AddMenu', '8.0.11');
    END IF;
END $EF$;
COMMIT;


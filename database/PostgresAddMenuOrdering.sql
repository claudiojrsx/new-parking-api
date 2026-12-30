START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    ALTER TABLE "PointTransactions" ADD "MenuOrderId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE TABLE "MenuOrders" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "PlaceName" character varying(160) NOT NULL,
        "UserId" uuid NOT NULL,
        "TableId" uuid,
        "TableName" character varying(40),
        "Status" character varying(20) NOT NULL,
        "Note" character varying(300),
        "StatusReason" character varying(500),
        "Total" numeric(12,2) NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        "DecidedAtUtc" timestamp with time zone,
        CONSTRAINT "PK_MenuOrders" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MenuOrders_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_MenuOrders_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE TABLE "MenuOrderSettings" (
        "ParkingLotId" uuid NOT NULL,
        "Enabled" boolean NOT NULL,
        "ValidationMode" character varying(20) NOT NULL,
        "CodeHash" character varying(128),
        "CodeExpiresAtUtc" timestamp with time zone,
        "CodeValidHours" integer,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_MenuOrderSettings" PRIMARY KEY ("ParkingLotId"),
        CONSTRAINT "FK_MenuOrderSettings_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE TABLE "MenuOrderTables" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Name" character varying(40) NOT NULL,
        "TokenHash" character varying(64) NOT NULL,
        "IsActive" boolean NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_MenuOrderTables" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MenuOrderTables_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE TABLE "MenuOrderValidations" (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Method" character varying(20) NOT NULL,
        "TableId" uuid,
        "TableName" character varying(40),
        "CredentialHash" character varying(128),
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "ExpiresAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_MenuOrderValidations" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MenuOrderValidations_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_MenuOrderValidations_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE TABLE "MenuOrderItems" (
        "Id" uuid NOT NULL,
        "MenuOrderId" uuid NOT NULL,
        "MenuItemId" uuid NOT NULL,
        "Name" character varying(80) NOT NULL,
        "UnitPrice" numeric(10,2) NOT NULL,
        "Quantity" integer NOT NULL,
        "Note" character varying(200),
        CONSTRAINT "PK_MenuOrderItems" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MenuOrderItems_MenuOrders_MenuOrderId" FOREIGN KEY ("MenuOrderId") REFERENCES "MenuOrders" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE UNIQUE INDEX "UX_PointTransactions_EarnMenuOrder" ON "PointTransactions" ("MenuOrderId") WHERE "MenuOrderId" IS NOT NULL AND "Type" = 'earn';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE INDEX "IX_MenuOrderItems_MenuItemId" ON "MenuOrderItems" ("MenuItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE INDEX "IX_MenuOrderItems_MenuOrderId" ON "MenuOrderItems" ("MenuOrderId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE INDEX "IX_MenuOrders_ParkingLotId_Status_CreatedAtUtc" ON "MenuOrders" ("ParkingLotId", "Status", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE INDEX "IX_MenuOrders_UserId_CreatedAtUtc" ON "MenuOrders" ("UserId", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE INDEX "IX_MenuOrders_UserId_ParkingLotId_CreatedAtUtc" ON "MenuOrders" ("UserId", "ParkingLotId", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE INDEX "IX_MenuOrderTables_ParkingLotId_CreatedAtUtc" ON "MenuOrderTables" ("ParkingLotId", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE INDEX "IX_MenuOrderTables_ParkingLotId_TokenHash" ON "MenuOrderTables" ("ParkingLotId", "TokenHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE INDEX "IX_MenuOrderValidations_ParkingLotId" ON "MenuOrderValidations" ("ParkingLotId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE INDEX "IX_MenuOrderValidations_TableId" ON "MenuOrderValidations" ("TableId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    CREATE INDEX "IX_MenuOrderValidations_UserId_ParkingLotId_ExpiresAtUtc" ON "MenuOrderValidations" ("UserId", "ParkingLotId", "ExpiresAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230193109_AddMenuOrdering') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261230193109_AddMenuOrdering', '8.0.11');
    END IF;
END $EF$;
COMMIT;


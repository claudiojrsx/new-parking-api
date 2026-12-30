START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrderSettings" ADD "PixKey" character varying(77);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrderSettings" ADD "PixMode" character varying(20) NOT NULL DEFAULT 'off';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrderSettings" ADD "PixReceiverCity" character varying(60);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrderSettings" ADD "PixReceiverName" character varying(100);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrders" ADD "PaymentMethod" character varying(20) NOT NULL DEFAULT 'payAtPlace';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrders" ADD "PaymentStatus" character varying(30) NOT NULL DEFAULT 'unpaid';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrders" ADD "PixAmount" numeric(12,2);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrders" ADD "PixKey" character varying(77);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrders" ADD "PixReceiverCity" character varying(60);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrders" ADD "PixReceiverName" character varying(100);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrders" ADD "PixTxId" character varying(25);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrders" ADD "SplitPeople" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrders" ADD "StockSettled" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuOrderItems" ADD "StockDecremented" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    ALTER TABLE "MenuItems" ADD "StockQuantity" integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    CREATE TABLE "MenuItemOptionGroups" (
        "Id" uuid NOT NULL,
        "MenuItemId" uuid NOT NULL,
        "Name" character varying(80) NOT NULL,
        "Required" boolean NOT NULL,
        "MinSelections" integer NOT NULL,
        "MaxSelections" integer NOT NULL,
        "SortOrder" integer NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_MenuItemOptionGroups" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MenuItemOptionGroups_MenuItems_MenuItemId" FOREIGN KEY ("MenuItemId") REFERENCES "MenuItems" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    CREATE TABLE "MenuOrderItemOptions" (
        "Id" uuid NOT NULL,
        "MenuOrderItemId" uuid NOT NULL,
        "MenuItemOptionId" uuid NOT NULL,
        "GroupName" character varying(80) NOT NULL,
        "OptionName" character varying(80) NOT NULL,
        "PriceDelta" numeric(10,2) NOT NULL,
        CONSTRAINT "PK_MenuOrderItemOptions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MenuOrderItemOptions_MenuOrderItems_MenuOrderItemId" FOREIGN KEY ("MenuOrderItemId") REFERENCES "MenuOrderItems" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    CREATE TABLE "MenuOrderSplitParts" (
        "Id" uuid NOT NULL,
        "MenuOrderId" uuid NOT NULL,
        "Index" integer NOT NULL,
        "Amount" numeric(12,2) NOT NULL,
        "PaymentStatus" character varying(30) NOT NULL,
        "PixKey" character varying(77),
        "PixReceiverName" character varying(100),
        "PixReceiverCity" character varying(60),
        "PixTxId" character varying(25),
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_MenuOrderSplitParts" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MenuOrderSplitParts_MenuOrders_MenuOrderId" FOREIGN KEY ("MenuOrderId") REFERENCES "MenuOrders" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    CREATE TABLE "MenuItemOptions" (
        "Id" uuid NOT NULL,
        "GroupId" uuid NOT NULL,
        "Name" character varying(80) NOT NULL,
        "PriceDelta" numeric(10,2) NOT NULL,
        "IsAvailable" boolean NOT NULL,
        "SortOrder" integer NOT NULL,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_MenuItemOptions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MenuItemOptions_MenuItemOptionGroups_GroupId" FOREIGN KEY ("GroupId") REFERENCES "MenuItemOptionGroups" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    CREATE INDEX "IX_MenuItemOptionGroups_MenuItemId_SortOrder" ON "MenuItemOptionGroups" ("MenuItemId", "SortOrder");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    CREATE INDEX "IX_MenuItemOptions_GroupId_SortOrder" ON "MenuItemOptions" ("GroupId", "SortOrder");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    CREATE INDEX "IX_MenuOrderItemOptions_MenuOrderItemId" ON "MenuOrderItemOptions" ("MenuOrderItemId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    CREATE UNIQUE INDEX "IX_MenuOrderSplitParts_MenuOrderId_Index" ON "MenuOrderSplitParts" ("MenuOrderId", "Index");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261230202616_AddMenuOrderingGoomer') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261230202616_AddMenuOrderingGoomer', '8.0.11');
    END IF;
END $EF$;
COMMIT;


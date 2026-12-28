START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225223003_AddNotifications') THEN
    ALTER TABLE "Users" ADD "NotifyCoupons" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225223003_AddNotifications') THEN
    ALTER TABLE "Users" ADD "NotifyDecisions" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225223003_AddNotifications') THEN
    ALTER TABLE "Users" ADD "NotifyMovement" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225223003_AddNotifications') THEN
    CREATE TABLE "UserNotifications" (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "Type" character varying(40) NOT NULL,
        "Category" character varying(20) NOT NULL,
        "Title" character varying(200) NOT NULL,
        "Body" character varying(1000) NOT NULL,
        "LinkUrl" character varying(200) NOT NULL,
        "PlaceId" uuid,
        "DedupeKey" character varying(120),
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "ReadAtUtc" timestamp with time zone,
        CONSTRAINT "PK_UserNotifications" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_UserNotifications_ParkingLots_PlaceId" FOREIGN KEY ("PlaceId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE,
        CONSTRAINT "FK_UserNotifications_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225223003_AddNotifications') THEN
    CREATE INDEX "IX_UserNotifications_PlaceId" ON "UserNotifications" ("PlaceId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225223003_AddNotifications') THEN
    CREATE INDEX "IX_UserNotifications_UserId_CreatedAtUtc" ON "UserNotifications" ("UserId", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225223003_AddNotifications') THEN
    CREATE UNIQUE INDEX "IX_UserNotifications_UserId_DedupeKey" ON "UserNotifications" ("UserId", "DedupeKey") WHERE "DedupeKey" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225223003_AddNotifications') THEN
    CREATE INDEX "IX_UserNotifications_UserId_ReadAtUtc" ON "UserNotifications" ("UserId", "ReadAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225223003_AddNotifications') THEN
    CREATE INDEX "IX_UserNotifications_UserId_Type_PlaceId_CreatedAtUtc" ON "UserNotifications" ("UserId", "Type", "PlaceId", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225223003_AddNotifications') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261225223003_AddNotifications', '8.0.11');
    END IF;
END $EF$;
COMMIT;


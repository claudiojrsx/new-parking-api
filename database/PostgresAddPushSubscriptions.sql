START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228185040_AddPushSubscriptions') THEN
    CREATE TABLE "PushSubscriptions" (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "Endpoint" character varying(2048) NOT NULL,
        "EndpointHash" character varying(64) NOT NULL,
        "P256dh" character varying(256) NOT NULL,
        "Auth" character varying(128) NOT NULL,
        "UserAgent" character varying(256),
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "LastUsedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_PushSubscriptions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_PushSubscriptions_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228185040_AddPushSubscriptions') THEN
    CREATE UNIQUE INDEX "IX_PushSubscriptions_EndpointHash" ON "PushSubscriptions" ("EndpointHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228185040_AddPushSubscriptions') THEN
    CREATE INDEX "IX_PushSubscriptions_UserId_LastUsedAtUtc" ON "PushSubscriptions" ("UserId", "LastUsedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261228185040_AddPushSubscriptions') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261228185040_AddPushSubscriptions', '8.0.11');
    END IF;
END $EF$;
COMMIT;


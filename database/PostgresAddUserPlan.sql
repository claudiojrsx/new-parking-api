START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229195133_AddUserPlan') THEN
    ALTER TABLE "Users" ADD "Plan" character varying(20) NOT NULL DEFAULT 'essential';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229195133_AddUserPlan') THEN
    ALTER TABLE "Users" ADD "PlanExpiresAtUtc" timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261229195133_AddUserPlan') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261229195133_AddUserPlan', '8.0.11');
    END IF;
END $EF$;
COMMIT;


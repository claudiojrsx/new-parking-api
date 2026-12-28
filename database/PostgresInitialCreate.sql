-- Parking — PostgreSQL: script idempotente da migration inicial
-- (20261223195826_InitialCreate, contexto PostgresParkingDbContext).
-- Gerado com: dotnet ef migrations script --idempotent
--   --project src/Parking.Infrastructure --startup-project src/Parking.Api
--   --context PostgresParkingDbContext
-- Pode rodar mais de uma vez: cada bloco só executa se a migration ainda
-- não estiver em __EFMigrationsHistory. Normalmente você NÃO precisa dele:
-- a API aplica as migrations com Database__ApplyMigrations=true ou com o
-- comando --migrate (ver README). Este arquivo é a alternativa manual
-- (psql -f database/PostgresInitialCreate.sql).

CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE TABLE "Users" (
        "Id" uuid NOT NULL,
        "Name" character varying(120) NOT NULL,
        "Email" character varying(180) NOT NULL,
        "PasswordHash" character varying(300) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Users" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE TABLE "ParkingLots" (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "Name" character varying(120) NOT NULL,
        "Address" character varying(250) NOT NULL,
        "Neighborhood" character varying(80),
        "Latitude" double precision NOT NULL,
        "Longitude" double precision NOT NULL,
        "Phone" character varying(20),
        "WhatsApp" character varying(20),
        "OpeningHours" character varying(120),
        "PhotoUrl" character varying(500),
        "Amenities" integer NOT NULL DEFAULT 0,
        "IsActive" boolean NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ParkingLots" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_ParkingLots_Users_OwnerId" FOREIGN KEY ("OwnerId") REFERENCES "Users" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE TABLE "PasswordResetTokens" (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "TokenHash" character varying(64) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "ExpiresAt" timestamp with time zone NOT NULL,
        "UsedAt" timestamp with time zone,
        "InvalidatedAt" timestamp with time zone,
        CONSTRAINT "PK_PasswordResetTokens" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_PasswordResetTokens_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE TABLE "Availabilities" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "TotalSpots" integer NOT NULL,
        "AvailableSpots" integer NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Availabilities" PRIMARY KEY ("Id"),
        CONSTRAINT "CK_Availabilities_Range" CHECK ("AvailableSpots" >= 0 AND "AvailableSpots" <= "TotalSpots"),
        CONSTRAINT "FK_Availabilities_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE TABLE "OpeningHours" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "DayOfWeek" integer NOT NULL,
        "OpensAt" time without time zone,
        "ClosesAt" time without time zone,
        "IsClosed" boolean NOT NULL,
        "Is24Hours" boolean NOT NULL,
        CONSTRAINT "PK_OpeningHours" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_OpeningHours_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE TABLE "PriceTables" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "FirstHour" numeric(10,2) NOT NULL,
        "AdditionalHour" numeric(10,2) NOT NULL,
        "DailyRate" numeric(10,2),
        "MonthlyRate" numeric(10,2),
        CONSTRAINT "PK_PriceTables" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_PriceTables_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE UNIQUE INDEX "IX_Availabilities_ParkingLotId" ON "Availabilities" ("ParkingLotId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE UNIQUE INDEX "IX_OpeningHours_ParkingLotId_DayOfWeek" ON "OpeningHours" ("ParkingLotId", "DayOfWeek");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE INDEX "IX_ParkingLots_Latitude_Longitude" ON "ParkingLots" ("Latitude", "Longitude");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE INDEX "IX_ParkingLots_OwnerId" ON "ParkingLots" ("OwnerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE UNIQUE INDEX "IX_PasswordResetTokens_TokenHash" ON "PasswordResetTokens" ("TokenHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE INDEX "IX_PasswordResetTokens_UserId" ON "PasswordResetTokens" ("UserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE UNIQUE INDEX "IX_PriceTables_ParkingLotId" ON "PriceTables" ("ParkingLotId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    CREATE UNIQUE INDEX "IX_Users_Email" ON "Users" ("Email");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261223195826_InitialCreate') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261223195826_InitialCreate', '8.0.11');
    END IF;
END $EF$;
COMMIT;


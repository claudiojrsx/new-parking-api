START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224170650_AddReviews') THEN
    CREATE TABLE "Reviews" (
        "Id" uuid NOT NULL,
        "ParkingLotId" uuid NOT NULL,
        "Rating" integer NOT NULL,
        "AuthorName" character varying(40) NOT NULL,
        "Comment" character varying(500),
        "ReviewerTokenHash" character varying(64) NOT NULL,
        "IsHidden" boolean NOT NULL,
        "OwnerResponse" character varying(500),
        "OwnerRespondedAtUtc" timestamp with time zone,
        "CreatedAtUtc" timestamp with time zone NOT NULL,
        "UpdatedAtUtc" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_Reviews" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Reviews_ParkingLots_ParkingLotId" FOREIGN KEY ("ParkingLotId") REFERENCES "ParkingLots" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224170650_AddReviews') THEN
    CREATE INDEX "IX_Reviews_ParkingLotId_IsHidden_CreatedAtUtc" ON "Reviews" ("ParkingLotId", "IsHidden", "CreatedAtUtc");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224170650_AddReviews') THEN
    CREATE UNIQUE INDEX "IX_Reviews_ParkingLotId_ReviewerTokenHash" ON "Reviews" ("ParkingLotId", "ReviewerTokenHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224170650_AddReviews') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224170650_AddReviews', '8.0.11');
    END IF;
END $EF$;
COMMIT;


-- Parking — PostgreSQL: migration AddPostalCode (CEP do local,
-- 20261224213435). Alternativa idempotente ao `dotnet ef database
-- update --context PostgresParkingDbContext`: pode rodar mais de uma
-- vez sem erro. Adiciona a coluna opcional PostalCode
-- (character varying(9), nullable) em ParkingLots; registros
-- existentes ficam com NULL = sem CEP.

START TRANSACTION;


DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224213435_AddPostalCode') THEN
    ALTER TABLE "ParkingLots" ADD "PostalCode" character varying(9);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224213435_AddPostalCode') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261224213435_AddPostalCode', '8.0.11');
    END IF;
END $EF$;
COMMIT;


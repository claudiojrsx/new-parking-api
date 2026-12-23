-- Parking — migration AddAmenities (comodidades do estacionamento)
-- Alternativa idempotente ao `dotnet ef database update`: pode rodar mais de
-- uma vez sem erro. Rode no banco ParkingDb que já tem as migrations
-- anteriores. Adiciona a coluna Amenities (flags como int) em ParkingLots;
-- registros existentes ficam com 0 = nenhuma comodidade.

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223173922_AddAmenities'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [Amenities] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223173922_AddAmenities'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261223173922_AddAmenities', N'8.0.11');
END;
GO

COMMIT;
GO

-- Parking — migration AddPostalCode (CEP do local, 20261224213416)
-- Alternativa idempotente ao `dotnet ef database update --context
-- SqlServerParkingDbContext`: pode rodar mais de uma vez sem erro.
-- Rode no banco ParkingDb que já tem as migrations anteriores.
-- Adiciona a coluna opcional PostalCode (nvarchar(9), nullable) em
-- ParkingLots; registros existentes ficam com NULL = sem CEP.

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224213416_AddPostalCode'
)
BEGIN
    ALTER TABLE [ParkingLots] ADD [PostalCode] nvarchar(9) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261224213416_AddPostalCode'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261224213416_AddPostalCode', N'8.0.11');
END;
GO

COMMIT;
GO


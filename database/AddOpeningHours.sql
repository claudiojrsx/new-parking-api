-- Parking — migration AddOpeningHours (horário de funcionamento estruturado)
-- Alternativa idempotente ao `dotnet ef database update`: pode rodar mais de
-- uma vez sem erro. Rode no banco ParkingDb que já tem a migration inicial
-- (database/InitialCreate.sql ou dotnet ef). Cria a tabela OpeningHours
-- (um registro por dia da semana de cada estacionamento).

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223125243_AddOpeningHours'
)
BEGIN
    CREATE TABLE [OpeningHours] (
        [Id] uniqueidentifier NOT NULL,
        [ParkingLotId] uniqueidentifier NOT NULL,
        [DayOfWeek] int NOT NULL,
        [OpensAt] time NULL,
        [ClosesAt] time NULL,
        [IsClosed] bit NOT NULL,
        [Is24Hours] bit NOT NULL,
        CONSTRAINT [PK_OpeningHours] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_OpeningHours_ParkingLots_ParkingLotId] FOREIGN KEY ([ParkingLotId]) REFERENCES [ParkingLots] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223125243_AddOpeningHours'
)
BEGIN
    CREATE UNIQUE INDEX [IX_OpeningHours_ParkingLotId_DayOfWeek] ON [OpeningHours] ([ParkingLotId], [DayOfWeek]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261223125243_AddOpeningHours'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261223125243_AddOpeningHours', N'8.0.11');
END;
GO

COMMIT;
GO


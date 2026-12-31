BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231151926_AddPlaceEventImage'
)
BEGIN
    ALTER TABLE [PlaceEvents] ADD [ImageUrl] nvarchar(500) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261231151926_AddPlaceEventImage'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261231151926_AddPlaceEventImage', N'8.0.11');
END;
GO

COMMIT;
GO


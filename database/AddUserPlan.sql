BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261229195050_AddUserPlan'
)
BEGIN
    ALTER TABLE [Users] ADD [Plan] nvarchar(20) NOT NULL DEFAULT N'essential';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261229195050_AddUserPlan'
)
BEGIN
    ALTER TABLE [Users] ADD [PlanExpiresAtUtc] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261229195050_AddUserPlan'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261229195050_AddUserPlan', N'8.0.11');
END;
GO

COMMIT;
GO


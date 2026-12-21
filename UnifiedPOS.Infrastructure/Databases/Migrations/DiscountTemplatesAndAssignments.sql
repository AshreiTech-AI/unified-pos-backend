BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    ALTER TABLE [DiscountConfigurationVersion] DROP CONSTRAINT [FK_DiscountConfigurationVersion_DiscountConfiguration_DiscountId_OrganizationId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    ALTER TABLE [DiscountReference] DROP CONSTRAINT [FK_DiscountReference_DiscountConfiguration_DiscountId_OrganizationId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    DROP INDEX [IX_DiscountReference_DiscountId_OrganizationId] ON [DiscountReference];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    DROP INDEX [IX_DiscountConfigurationVersion_DiscountId_OrganizationId] ON [DiscountConfigurationVersion];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    ALTER TABLE [DiscountConfiguration] DROP CONSTRAINT [AK_DiscountConfiguration_Id_OrganizationId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    DROP INDEX [IX_DiscountConfiguration_OrganizationId_Coupon] ON [DiscountConfiguration];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    DROP INDEX [IX_DiscountConfiguration_OrganizationId_Name_Id] ON [DiscountConfiguration];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    ALTER TABLE [DiscountConfiguration] DROP CONSTRAINT [CK_DiscountConfiguration_State];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[DiscountConfigurationVersion]') AND [c].[name] = N'OrganizationId');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [DiscountConfigurationVersion] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [DiscountConfigurationVersion] ALTER COLUMN [OrganizationId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[DiscountConfiguration]') AND [c].[name] = N'OrganizationId');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [DiscountConfiguration] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [DiscountConfiguration] ALTER COLUMN [OrganizationId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    ALTER TABLE [DiscountConfiguration] ADD [CreatedBy] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    CREATE TABLE [DiscountOrganizationAssignment] (
        [Id] uniqueidentifier NOT NULL,
        [DiscountId] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [State] nvarchar(16) NOT NULL,
        [Revision] bigint NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_DiscountOrganizationAssignment] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_DiscountOrganizationAssignment_State] CHECK ([Revision] > 0 AND [State] IN ('inactive','active')),
        CONSTRAINT [FK_DiscountOrganizationAssignment_DiscountConfiguration_DiscountId] FOREIGN KEY ([DiscountId]) REFERENCES [DiscountConfiguration] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_DiscountOrganizationAssignment_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN

    INSERT INTO [DiscountOrganizationAssignment] ([Id], [DiscountId], [OrganizationId], [State], [Revision], [CreatedOn], [ModifiedOn])
    SELECT NEWID(), d.[Id], d.[OrganizationId], CASE WHEN d.[State] = 'active' THEN 'active' ELSE 'inactive' END, CAST(1 AS bigint), d.[CreatedOn], d.[ModifiedOn]
    FROM [DiscountConfiguration] d
    WHERE d.[OrganizationId] IS NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    UPDATE [DiscountConfiguration] SET [State] = 'configured' WHERE [State] IN ('active', 'paused');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    EXEC(N'ALTER TABLE [DiscountConfiguration] ADD CONSTRAINT [CK_DiscountConfiguration_State] CHECK ([Revision] > 0 AND [State] IN (''draft'',''configured'',''archived'') AND ISJSON([ConfigurationJson]) = 1)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_DiscountConfiguration_OrganizationId_Coupon] ON [DiscountConfiguration] ([OrganizationId], [Coupon]) WHERE [Coupon] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    CREATE INDEX [IX_DiscountConfiguration_OrganizationId_Name_Id] ON [DiscountConfiguration] ([OrganizationId], [Name], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DiscountOrganizationAssignment_DiscountId_OrganizationId] ON [DiscountOrganizationAssignment] ([DiscountId], [OrganizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    CREATE INDEX [IX_DiscountOrganizationAssignment_OrganizationId_State_DiscountId] ON [DiscountOrganizationAssignment] ([OrganizationId], [State], [DiscountId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    ALTER TABLE [DiscountConfigurationVersion] ADD CONSTRAINT [FK_DiscountConfigurationVersion_DiscountConfiguration_DiscountId] FOREIGN KEY ([DiscountId]) REFERENCES [DiscountConfiguration] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    ALTER TABLE [DiscountReference] ADD CONSTRAINT [FK_DiscountReference_DiscountConfiguration_DiscountId] FOREIGN KEY ([DiscountId]) REFERENCES [DiscountConfiguration] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261221173637_DiscountTemplatesAndAssignments'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261221173637_DiscountTemplatesAndAssignments', N'10.0.14');
END;

COMMIT;
GO


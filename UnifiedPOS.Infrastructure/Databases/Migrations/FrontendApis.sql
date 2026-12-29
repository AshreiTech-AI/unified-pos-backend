BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228221632_FrontendApis'
)
BEGIN
    ALTER TABLE [Product] ADD [HasVariants] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228221632_FrontendApis'
)
BEGIN
    ALTER TABLE [Product] ADD [VariantAttributesJson] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228221632_FrontendApis'
)
BEGIN
    ALTER TABLE [Category] ADD [Revision] bigint NOT NULL DEFAULT CAST(1 AS bigint);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228221632_FrontendApis'
)
BEGIN
    CREATE TABLE [WarehouseMovement] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [ProductId] uniqueidentifier NOT NULL,
        [QuantityDelta] int NOT NULL,
        [ResultingOnHand] int NOT NULL,
        [Reason] nvarchar(16) NOT NULL,
        [Note] nvarchar(500) NOT NULL,
        [ActorId] uniqueidentifier NOT NULL,
        [StoreId] uniqueidentifier NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_WarehouseMovement] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_WarehouseMovement_Location_StoreId] FOREIGN KEY ([StoreId]) REFERENCES [Location] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_WarehouseMovement_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_WarehouseMovement_Product_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Product] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228221632_FrontendApis'
)
BEGIN
    CREATE TABLE [WarehouseStock] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizationId] uniqueidentifier NOT NULL,
        [ProductId] uniqueidentifier NOT NULL,
        [Quantity] int NOT NULL,
        [CreatedOn] datetime2 NOT NULL,
        [ModifiedOn] datetime2 NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_WarehouseStock] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_WarehouseStock_Quantity] CHECK ([Quantity] >= 0),
        CONSTRAINT [FK_WarehouseStock_Organization_OrganizationId] FOREIGN KEY ([OrganizationId]) REFERENCES [Organization] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_WarehouseStock_Product_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Product] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228221632_FrontendApis'
)
BEGIN
    CREATE INDEX [IX_WarehouseMovement_OrganizationId_CreatedOn] ON [WarehouseMovement] ([OrganizationId], [CreatedOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228221632_FrontendApis'
)
BEGIN
    CREATE INDEX [IX_WarehouseMovement_ProductId] ON [WarehouseMovement] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228221632_FrontendApis'
)
BEGIN
    CREATE INDEX [IX_WarehouseMovement_StoreId] ON [WarehouseMovement] ([StoreId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228221632_FrontendApis'
)
BEGIN
    CREATE UNIQUE INDEX [IX_WarehouseStock_OrganizationId_ProductId] ON [WarehouseStock] ([OrganizationId], [ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228221632_FrontendApis'
)
BEGIN
    CREATE INDEX [IX_WarehouseStock_ProductId] ON [WarehouseStock] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261228221632_FrontendApis'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261228221632_FrontendApis', N'10.0.14');
END;

COMMIT;
GO


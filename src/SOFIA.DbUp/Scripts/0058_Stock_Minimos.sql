-- Reorder point per product and branch
IF OBJECT_ID('Stock_Minimos', 'U') IS NULL
    CREATE TABLE Stock_Minimos (
        Stock_Minimo_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Stock_Minimos PRIMARY KEY,
        Sucursal_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Stock_Minimos_Sucursal REFERENCES Sucursales (Sucursal_ID),
        Producto_ID UNIQUEIDENTIFIER NOT NULL,
        Minimo DECIMAL(12,4) NOT NULL CONSTRAINT CK_Stock_Minimos_Minimo CHECK (Minimo >= 0),
        TenantId UNIQUEIDENTIFIER NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        CreatedBy VARCHAR(100) NULL,
        LastModifiedAt DATETIMEOFFSET NULL,
        LastModifiedBy VARCHAR(100) NULL,
        IsDeleted BIT NOT NULL DEFAULT 0,
        DeletedAt DATETIMEOFFSET NULL,
        DeletedBy VARCHAR(100) NULL
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_Stock_Minimos_Sucursal_Producto')
    CREATE UNIQUE INDEX UX_Stock_Minimos_Sucursal_Producto ON Stock_Minimos (TenantId, Sucursal_ID, Producto_ID) WHERE IsDeleted = 0;
GO

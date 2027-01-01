-- Purchase orders and their receptions
IF OBJECT_ID('Ordenes_Compra', 'U') IS NULL
    CREATE TABLE Ordenes_Compra (
        Orden_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Ordenes_Compra PRIMARY KEY,
        Numero INT NOT NULL,
        Sucursal_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Ordenes_Compra_Sucursal REFERENCES Sucursales (Sucursal_ID),
        Proveedor_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Ordenes_Compra_Proveedor REFERENCES Proveedores_Dist (Proveedor_ID),
        Empleado_ID UNIQUEIDENTIFIER NOT NULL,
        Estado INT NOT NULL,
        Fecha_Entrega_Esperada DATE NULL,
        Fecha_Envio DATETIMEOFFSET NULL,
        Fecha_Cierre DATETIMEOFFSET NULL,
        Notas NVARCHAR(500) NULL,
        RowVersion ROWVERSION NOT NULL,
        TenantId UNIQUEIDENTIFIER NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        CreatedBy VARCHAR(100) NULL,
        LastModifiedAt DATETIMEOFFSET NULL,
        LastModifiedBy VARCHAR(100) NULL,
        IsDeleted BIT NOT NULL DEFAULT 0,
        DeletedAt DATETIMEOFFSET NULL,
        DeletedBy VARCHAR(100) NULL,
        CONSTRAINT UX_Ordenes_Compra_Tenant_Numero UNIQUE (TenantId, Numero)
    );
GO
IF OBJECT_ID('Ordenes_Compra_Detalle', 'U') IS NULL
    CREATE TABLE Ordenes_Compra_Detalle (
        Detalle_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Ordenes_Compra_Detalle PRIMARY KEY,
        Orden_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Ordenes_Compra_Detalle_Orden REFERENCES Ordenes_Compra (Orden_ID),
        Producto_ID UNIQUEIDENTIFIER NOT NULL,
        Producto_Nombre NVARCHAR(255) NOT NULL,
        Presentacion_ID UNIQUEIDENTIFIER NULL,
        Unidad_Descripcion NVARCHAR(100) NOT NULL,
        Factor_Unidad_Base DECIMAL(12,4) NOT NULL,
        Cantidad DECIMAL(12,4) NOT NULL,
        Cantidad_Recibida DECIMAL(12,4) NOT NULL,
        Costo_Unitario_Base_Esperado DECIMAL(12,4) NOT NULL,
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
IF OBJECT_ID('Recepciones_Compra', 'U') IS NULL
    CREATE TABLE Recepciones_Compra (
        Recepcion_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Recepciones_Compra PRIMARY KEY,
        Orden_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Recepciones_Compra_Orden REFERENCES Ordenes_Compra (Orden_ID),
        Empleado_ID UNIQUEIDENTIFIER NOT NULL,
        Documento NVARCHAR(50) NULL,
        Fecha DATETIMEOFFSET NOT NULL,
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
IF OBJECT_ID('Recepciones_Compra_Detalle', 'U') IS NULL
    CREATE TABLE Recepciones_Compra_Detalle (
        Recepcion_Detalle_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Recepciones_Compra_Detalle PRIMARY KEY,
        Recepcion_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Recepciones_Detalle_Recepcion REFERENCES Recepciones_Compra (Recepcion_ID),
        Orden_Detalle_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Recepciones_Detalle_Linea REFERENCES Ordenes_Compra_Detalle (Detalle_ID),
        Lote_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Recepciones_Detalle_Lote REFERENCES Lotes_Inventario (Lote_ID),
        Cantidad DECIMAL(12,4) NOT NULL,
        Cantidad_Base DECIMAL(12,4) NOT NULL,
        Costo_Unitario_Base DECIMAL(12,4) NOT NULL,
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

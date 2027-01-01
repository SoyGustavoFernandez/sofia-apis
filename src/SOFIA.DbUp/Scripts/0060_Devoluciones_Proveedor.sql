-- Goods sent back to suppliers
IF OBJECT_ID('Devoluciones_Proveedor', 'U') IS NULL
    CREATE TABLE Devoluciones_Proveedor (
        Devolucion_Proveedor_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Devoluciones_Proveedor PRIMARY KEY,
        Orden_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Devoluciones_Proveedor_Orden REFERENCES Ordenes_Compra (Orden_ID),
        Proveedor_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Devoluciones_Proveedor_Proveedor REFERENCES Proveedores_Dist (Proveedor_ID),
        Sucursal_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Devoluciones_Proveedor_Sucursal REFERENCES Sucursales (Sucursal_ID),
        Empleado_ID UNIQUEIDENTIFIER NOT NULL,
        Motivo INT NOT NULL,
        Notas NVARCHAR(500) NULL,
        Fecha DATETIMEOFFSET NOT NULL,
        Monto DECIMAL(12,2) NOT NULL,
        Saldo_Favor DECIMAL(12,2) NOT NULL CONSTRAINT CK_Devoluciones_Proveedor_Saldo CHECK (Saldo_Favor >= 0),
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
IF OBJECT_ID('Devoluciones_Proveedor_Detalle', 'U') IS NULL
    CREATE TABLE Devoluciones_Proveedor_Detalle (
        Devolucion_Detalle_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Devoluciones_Proveedor_Detalle PRIMARY KEY,
        Devolucion_Proveedor_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Devoluciones_Detalle_Devolucion REFERENCES Devoluciones_Proveedor (Devolucion_Proveedor_ID),
        Recepcion_Detalle_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Devoluciones_Detalle_Recepcion REFERENCES Recepciones_Compra_Detalle (Recepcion_Detalle_ID),
        Lote_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Devoluciones_Detalle_Lote REFERENCES Lotes_Inventario (Lote_ID),
        Producto_Nombre NVARCHAR(255) NOT NULL,
        Numero_Lote NVARCHAR(100) NOT NULL,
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

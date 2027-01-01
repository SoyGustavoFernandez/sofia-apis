-- Debt left by each reception, its payments and the credit days of a supplier
IF COL_LENGTH('Proveedores_Dist', 'Dias_Credito') IS NULL
    ALTER TABLE Proveedores_Dist ADD Dias_Credito INT NOT NULL CONSTRAINT DF_Proveedores_Dias_Credito DEFAULT 0;
GO
IF OBJECT_ID('Cuentas_Por_Pagar', 'U') IS NULL
    CREATE TABLE Cuentas_Por_Pagar (
        Cuenta_Por_Pagar_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Cuentas_Por_Pagar PRIMARY KEY,
        Proveedor_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Cuentas_Por_Pagar_Proveedor REFERENCES Proveedores_Dist (Proveedor_ID),
        Sucursal_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Cuentas_Por_Pagar_Sucursal REFERENCES Sucursales (Sucursal_ID),
        Orden_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Cuentas_Por_Pagar_Orden REFERENCES Ordenes_Compra (Orden_ID),
        Recepcion_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Cuentas_Por_Pagar_Recepcion REFERENCES Recepciones_Compra (Recepcion_ID),
        Documento NVARCHAR(50) NULL,
        Monto DECIMAL(12,2) NOT NULL,
        Monto_Pagado DECIMAL(12,2) NOT NULL,
        Monto_Acreditado DECIMAL(12,2) NOT NULL,
        Fecha_Emision DATE NOT NULL,
        Fecha_Vencimiento DATE NOT NULL,
        RowVersion ROWVERSION NOT NULL,
        TenantId UNIQUEIDENTIFIER NULL,
        CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET(),
        CreatedBy VARCHAR(100) NULL,
        LastModifiedAt DATETIMEOFFSET NULL,
        LastModifiedBy VARCHAR(100) NULL,
        IsDeleted BIT NOT NULL DEFAULT 0,
        DeletedAt DATETIMEOFFSET NULL,
        DeletedBy VARCHAR(100) NULL,
        CONSTRAINT CK_Cuentas_Por_Pagar_Saldo CHECK (Monto_Pagado >= 0 AND Monto_Acreditado >= 0 AND Monto_Pagado + Monto_Acreditado <= Monto)
    );
GO
IF OBJECT_ID('Pagos_Proveedor', 'U') IS NULL
    CREATE TABLE Pagos_Proveedor (
        Pago_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Pagos_Proveedor PRIMARY KEY,
        Cuenta_Por_Pagar_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Pagos_Proveedor_Cuenta REFERENCES Cuentas_Por_Pagar (Cuenta_Por_Pagar_ID),
        Monto DECIMAL(12,2) NOT NULL,
        Fecha DATE NOT NULL,
        Metodo INT NOT NULL,
        Referencia NVARCHAR(100) NULL,
        Empleado_ID UNIQUEIDENTIFIER NOT NULL,
        Anulado_En DATETIMEOFFSET NULL,
        Anulado_Por_ID UNIQUEIDENTIFIER NULL,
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

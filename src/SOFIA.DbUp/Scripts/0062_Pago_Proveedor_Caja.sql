-- The drawer a supplier was paid from, so the cash count expects less
IF COL_LENGTH('Pagos_Proveedor', 'Sesion_ID') IS NULL
    ALTER TABLE Pagos_Proveedor ADD Sesion_ID UNIQUEIDENTIFIER NULL
        CONSTRAINT FK_Pagos_Proveedor_Sesion REFERENCES POS_Sesiones_Caja (Sesion_ID);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Pagos_Proveedor_Sesion')
    CREATE INDEX IX_Pagos_Proveedor_Sesion ON Pagos_Proveedor (Sesion_ID) WHERE Sesion_ID IS NOT NULL;
GO

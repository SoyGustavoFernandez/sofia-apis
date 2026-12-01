IF OBJECT_ID('dbo.Transferencias_Solicitud_Lineas', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Transferencias_Solicitud_Lineas (
        Id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Transferencias_Solicitud_Lineas PRIMARY KEY,
        TransferenciaId UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.Transferencias_Cab(Transferencia_ID),
        ProductoId UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.Medicamentos(Producto_ID),
        PresentacionId UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.Presentaciones_Venta(Presentacion_ID),
        UnidadesPorPresentacion DECIMAL(12,4) NOT NULL CHECK (UnidadesPorPresentacion > 0),
        CantidadSolicitada DECIMAL(12,4) NOT NULL CHECK (CantidadSolicitada > 0),
        CantidadAceptada DECIMAL(12,4) NOT NULL,
        ReservaHasta DATETIMEOFFSET NULL,
        TenantId UNIQUEIDENTIFIER NULL,
        CreatedAt DATETIMEOFFSET NOT NULL,
        CreatedBy NVARCHAR(100) NULL,
        LastModifiedAt DATETIMEOFFSET NULL,
        LastModifiedBy NVARCHAR(100) NULL,
        IsDeleted BIT NOT NULL DEFAULT 0,
        DeletedAt DATETIMEOFFSET NULL,
        DeletedBy NVARCHAR(100) NULL,
        CONSTRAINT CHK_Transferencias_Solicitud_Aceptada CHECK (CantidadAceptada BETWEEN 0 AND CantidadSolicitada)
    );
    CREATE INDEX IX_Transferencias_Solicitud_Reserva ON dbo.Transferencias_Solicitud_Lineas (TenantId, ProductoId, ReservaHasta)
        INCLUDE (TransferenciaId, CantidadAceptada, UnidadesPorPresentacion) WHERE ReservaHasta IS NOT NULL AND IsDeleted = 0;
    CREATE INDEX IX_Transferencias_Solicitud_Cab ON dbo.Transferencias_Solicitud_Lineas (TransferenciaId);
END;
GO

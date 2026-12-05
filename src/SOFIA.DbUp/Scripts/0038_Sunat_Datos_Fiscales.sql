-- Establishment code and print format per branch, IGV affectation per product, service and sale line, unaffected amount per document
BEGIN TRY
    BEGIN TRAN;
    IF COL_LENGTH('Sucursales', 'Codigo_Establecimiento') IS NULL
        ALTER TABLE Sucursales ADD Codigo_Establecimiento CHAR(4) NULL
            CONSTRAINT CHK_Sucursales_Codigo_Establecimiento CHECK (Codigo_Establecimiento LIKE '[0-9][0-9][0-9][0-9]');
    IF COL_LENGTH('Sucursales', 'Formato_Impresion') IS NULL
        ALTER TABLE Sucursales ADD Formato_Impresion VARCHAR(10) NOT NULL
            CONSTRAINT DF_Sucursales_Formato_Impresion DEFAULT 'ticket80'
            CONSTRAINT CHK_Sucursales_Formato_Impresion CHECK (Formato_Impresion IN ('a4', 'ticket80', 'ticket58'));
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO

BEGIN TRY
    BEGIN TRAN;
    IF COL_LENGTH('Medicamentos', 'Afectacion_IGV') IS NULL
        ALTER TABLE Medicamentos ADD Afectacion_IGV VARCHAR(10) NOT NULL
            CONSTRAINT DF_Medicamentos_Afectacion_IGV DEFAULT 'Gravado'
            CONSTRAINT CHK_Medicamentos_Afectacion_IGV CHECK (Afectacion_IGV IN ('Gravado', 'Exonerado', 'Inafecto'));
    IF COL_LENGTH('Servicios_Catalogo', 'AfectacionIgv') IS NULL
        ALTER TABLE Servicios_Catalogo ADD AfectacionIgv VARCHAR(10) NOT NULL
            CONSTRAINT DF_Servicios_Catalogo_AfectacionIgv DEFAULT 'Gravado'
            CONSTRAINT CHK_Servicios_Catalogo_AfectacionIgv CHECK (AfectacionIgv IN ('Gravado', 'Exonerado', 'Inafecto'));
    IF COL_LENGTH('Ventas_Detalle', 'Afectacion_IGV') IS NULL
        ALTER TABLE Ventas_Detalle ADD Afectacion_IGV VARCHAR(10) NOT NULL
            CONSTRAINT DF_Ventas_Detalle_Afectacion_IGV DEFAULT 'Gravado'
            CONSTRAINT CHK_Ventas_Detalle_Afectacion_IGV CHECK (Afectacion_IGV IN ('Gravado', 'Exonerado', 'Inafecto'));
    IF COL_LENGTH('Ventas_Servicios', 'AfectacionIgv') IS NULL
        ALTER TABLE Ventas_Servicios ADD AfectacionIgv VARCHAR(10) NOT NULL
            CONSTRAINT DF_Ventas_Servicios_AfectacionIgv DEFAULT 'Gravado'
            CONSTRAINT CHK_Ventas_Servicios_AfectacionIgv CHECK (AfectacionIgv IN ('Gravado', 'Exonerado', 'Inafecto'));
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO

BEGIN TRY
    BEGIN TRAN;
    IF COL_LENGTH('SUNAT_Comprobantes_Emitidos', 'Monto_Inafecto') IS NULL
        ALTER TABLE SUNAT_Comprobantes_Emitidos ADD Monto_Inafecto DECIMAL(12,2) NOT NULL
            CONSTRAINT DF_SUNAT_Comprobantes_Emitidos_Monto_Inafecto DEFAULT 0;
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO

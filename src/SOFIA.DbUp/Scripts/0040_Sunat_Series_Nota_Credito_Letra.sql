-- A branch may keep one B and one F credit note series active, so the active series unique gains the credit note letter
BEGIN TRY
    BEGIN TRAN;
    IF COL_LENGTH('SUNAT_Series_Fiscales', 'Letra_Nota_Credito') IS NULL
        ALTER TABLE SUNAT_Series_Fiscales ADD Letra_Nota_Credito
            AS CAST(CASE WHEN Tipo_Comprobante = '07' THEN LEFT(Prefijo_Serie, 1) ELSE '' END AS VARCHAR(1)) PERSISTED;
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO

BEGIN TRY
    BEGIN TRAN;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes i
                   JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                   JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                   WHERE i.object_id = OBJECT_ID('SUNAT_Series_Fiscales') AND i.name = 'UX_SUNAT_Series_Fiscales_Sucursal_Tipo_Activa' AND c.name = 'Letra_Nota_Credito')
    BEGIN
        DROP INDEX IF EXISTS UX_SUNAT_Series_Fiscales_Sucursal_Tipo_Activa ON SUNAT_Series_Fiscales;
        CREATE UNIQUE INDEX UX_SUNAT_Series_Fiscales_Sucursal_Tipo_Activa
            ON SUNAT_Series_Fiscales (Sucursal_ID, Tipo_Comprobante, Letra_Nota_Credito)
            WHERE Estado_Serie = 'Activa' AND IsDeleted = 0;
    END;
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO

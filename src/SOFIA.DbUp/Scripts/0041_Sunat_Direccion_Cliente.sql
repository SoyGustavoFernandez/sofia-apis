-- Customer address of an invoice, optional and sent to the billing API
BEGIN TRY
    BEGIN TRAN;
    IF COL_LENGTH('SUNAT_Comprobantes_Emitidos', 'Direccion_Cliente') IS NULL
        ALTER TABLE SUNAT_Comprobantes_Emitidos ADD Direccion_Cliente NVARCHAR(200) NULL;
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO

-- Link of a corrected document to the rejected one it replaces, and of a void credit note to the document it cancels
BEGIN TRY
    BEGIN TRAN;
    IF COL_LENGTH('SUNAT_Comprobantes_Emitidos', 'Reemplaza_Comprobante_ID') IS NULL
        ALTER TABLE SUNAT_Comprobantes_Emitidos ADD Reemplaza_Comprobante_ID UNIQUEIDENTIFIER NULL
            CONSTRAINT FK_SUNAT_Comprobantes_Emitidos_Reemplaza REFERENCES SUNAT_Comprobantes_Emitidos (Comprobante_ID);
    IF COL_LENGTH('SUNAT_Comprobantes_Emitidos', 'Anula_Comprobante_ID') IS NULL
        ALTER TABLE SUNAT_Comprobantes_Emitidos ADD Anula_Comprobante_ID UNIQUEIDENTIFIER NULL
            CONSTRAINT FK_SUNAT_Comprobantes_Emitidos_Anula REFERENCES SUNAT_Comprobantes_Emitidos (Comprobante_ID);
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO
-- A rejected document is replaced once; the new columns are only visible to a later batch
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_SUNAT_Comprobantes_Emitidos_Reemplaza')
    CREATE UNIQUE INDEX UX_SUNAT_Comprobantes_Emitidos_Reemplaza ON SUNAT_Comprobantes_Emitidos (Reemplaza_Comprobante_ID) WHERE Reemplaza_Comprobante_ID IS NOT NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SUNAT_Comprobantes_Emitidos_Anula')
    CREATE INDEX IX_SUNAT_Comprobantes_Emitidos_Anula ON SUNAT_Comprobantes_Emitidos (Anula_Comprobante_ID) WHERE Anula_Comprobante_ID IS NOT NULL;
GO

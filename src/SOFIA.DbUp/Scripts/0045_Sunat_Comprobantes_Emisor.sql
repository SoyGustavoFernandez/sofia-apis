-- Issuer data saved with each document so later changes to the company or branch do not rewrite past receipts
BEGIN TRY
    BEGIN TRAN;
    IF COL_LENGTH('SUNAT_Comprobantes_Emitidos', 'Emisor_Razon_Social') IS NULL
        ALTER TABLE SUNAT_Comprobantes_Emitidos ADD Emisor_Razon_Social NVARCHAR(200) NULL;
    IF COL_LENGTH('SUNAT_Comprobantes_Emitidos', 'Emisor_Ruc') IS NULL
        ALTER TABLE SUNAT_Comprobantes_Emitidos ADD Emisor_Ruc NVARCHAR(11) NULL;
    IF COL_LENGTH('SUNAT_Comprobantes_Emitidos', 'Emisor_Direccion') IS NULL
        ALTER TABLE SUNAT_Comprobantes_Emitidos ADD Emisor_Direccion NVARCHAR(255) NULL;
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO

-- Existing documents take the issuer as it is today, the best that can be recovered for them
UPDATE c
SET c.Emisor_Razon_Social = e.Nombre,
    c.Emisor_Ruc = e.RUC,
    c.Emisor_Direccion = s.Direccion_Fisica
FROM SUNAT_Comprobantes_Emitidos c
JOIN Ventas_Cabecera v ON v.Transaccion_ID = c.Transaccion_ID
JOIN Sucursales s ON s.Sucursal_ID = v.Sucursal_ID
JOIN Empresas e ON e.Empresa_ID = s.Empresa_ID
WHERE c.Emisor_Razon_Social IS NULL AND c.Emisor_Ruc IS NULL AND c.Emisor_Direccion IS NULL;
GO

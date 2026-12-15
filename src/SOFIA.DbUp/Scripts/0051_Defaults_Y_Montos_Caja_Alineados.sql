-- Aligns old defaults and cash amount precision with what the application and the EF model use
DECLARE @sql NVARCHAR(MAX) = N'';
SELECT @sql += N'ALTER TABLE ' + QUOTENAME(OBJECT_NAME(dc.parent_object_id)) + N' DROP CONSTRAINT ' + QUOTENAME(dc.name) + N';'
FROM sys.default_constraints dc
JOIN sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
WHERE (OBJECT_NAME(dc.parent_object_id) = 'SUNAT_Comprobantes_Emitidos' AND c.name = 'Estado_Aceptacion' AND dc.definition LIKE '%Pendiente%')
   OR (OBJECT_NAME(dc.parent_object_id) = 'Magistrales_Ordenes_Produccion' AND c.name = 'Estado_Produccion' AND dc.definition LIKE '%En_Proceso%');
EXEC sp_executesql @sql;
GO

IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = 'DF_SUNAT_Comprobantes_Estado_Aceptacion')
    ALTER TABLE SUNAT_Comprobantes_Emitidos ADD CONSTRAINT DF_SUNAT_Comprobantes_Estado_Aceptacion DEFAULT 'NoEnviado' FOR Estado_Aceptacion;
GO

IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = 'DF_Magistrales_Ordenes_Estado_Produccion')
    ALTER TABLE Magistrales_Ordenes_Produccion ADD CONSTRAINT DF_Magistrales_Ordenes_Estado_Produccion DEFAULT 'Iniciada' FOR Estado_Produccion;
GO

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('POS_Sesiones_Caja') AND name = 'Monto_Apertura_Efectivo' AND precision = 10)
    ALTER TABLE POS_Sesiones_Caja ALTER COLUMN Monto_Apertura_Efectivo DECIMAL(12,2) NOT NULL;
GO

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('POS_Sesiones_Caja') AND name = 'Monto_Cierre_Calculado' AND precision = 10)
    ALTER TABLE POS_Sesiones_Caja ALTER COLUMN Monto_Cierre_Calculado DECIMAL(12,2) NULL;
GO

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('POS_Sesiones_Caja') AND name = 'Monto_Cierre_Declarado' AND precision = 10)
    ALTER TABLE POS_Sesiones_Caja ALTER COLUMN Monto_Cierre_Declarado DECIMAL(12,2) NULL;
GO

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('POS_Sesiones_Caja') AND name = 'Diferencia_Arqueo' AND precision = 10)
    ALTER TABLE POS_Sesiones_Caja ALTER COLUMN Diferencia_Arqueo DECIMAL(12,2) NULL;
GO

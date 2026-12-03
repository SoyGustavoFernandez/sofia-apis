-- A line without presentation is expressed in the base unit of the product
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Transferencias_Solicitud_Lineas') AND name = 'PresentacionId' AND is_nullable = 0)
    ALTER TABLE dbo.Transferencias_Solicitud_Lineas ALTER COLUMN PresentacionId UNIQUEIDENTIFIER NULL;
GO

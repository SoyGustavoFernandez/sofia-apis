-- A company cannot repeat an establishment code: SUNAT identifies each branch by it
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_Sucursales_Empresa_Codigo_Establecimiento' AND object_id = OBJECT_ID('Sucursales'))
   AND NOT EXISTS (SELECT 1 FROM Sucursales WHERE Codigo_Establecimiento IS NOT NULL AND Empresa_ID IS NOT NULL AND IsDeleted = 0 GROUP BY Empresa_ID, Codigo_Establecimiento HAVING COUNT(*) > 1)
    CREATE UNIQUE INDEX UX_Sucursales_Empresa_Codigo_Establecimiento ON Sucursales (Empresa_ID, Codigo_Establecimiento) WHERE Codigo_Establecimiento IS NOT NULL AND Empresa_ID IS NOT NULL AND IsDeleted = 0;
GO

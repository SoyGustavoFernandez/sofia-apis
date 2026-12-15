-- One employee manages at most one active branch, as the EF model assumes
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_Sucursales_Gerente' AND object_id = OBJECT_ID('Sucursales'))
   AND NOT EXISTS (SELECT 1 FROM Sucursales WHERE Gerente_ID IS NOT NULL AND IsDeleted = 0 GROUP BY Gerente_ID HAVING COUNT(*) > 1)
    CREATE UNIQUE INDEX UX_Sucursales_Gerente ON Sucursales (Gerente_ID) WHERE Gerente_ID IS NOT NULL AND IsDeleted = 0;
GO

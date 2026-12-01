ALTER TABLE dbo.Transferencias_Cab ALTER COLUMN Fecha_Despacho DATETIME NULL;
GO
IF COL_LENGTH('dbo.Transferencias_Cab','SucursalIniciadoraId') IS NULL
    ALTER TABLE dbo.Transferencias_Cab ADD SucursalIniciadoraId UNIQUEIDENTIFIER NULL REFERENCES dbo.Sucursales(Sucursal_ID), VenceEl DATETIMEOFFSET NULL, MotivoCierre NVARCHAR(500) NULL;
GO
IF COL_LENGTH('dbo.Transferencias_Cab','TransferenciaOriginalId') IS NULL
BEGIN
    ALTER TABLE dbo.Transferencias_Cab ADD TransferenciaOriginalId UNIQUEIDENTIFIER NULL REFERENCES dbo.Transferencias_Cab(Transferencia_ID);
END;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Transferencias_Cab') AND name = 'IX_Transferencias_Original')
    CREATE INDEX IX_Transferencias_Original ON dbo.Transferencias_Cab(TransferenciaOriginalId) WHERE TransferenciaOriginalId IS NOT NULL;
GO
IF OBJECT_ID('dbo.CHK_Estado_Logistico','C') IS NOT NULL
    ALTER TABLE dbo.Transferencias_Cab DROP CONSTRAINT CHK_Estado_Logistico;
ALTER TABLE dbo.Transferencias_Cab ADD CONSTRAINT CHK_Estado_Logistico CHECK (Estado_Logistico IN ('Iniciada','Aprobada','En_Transito','Recibida_Parcial','Completada','Cancelada','Vencida','Cerrada_Con_Diferencia'));
GO

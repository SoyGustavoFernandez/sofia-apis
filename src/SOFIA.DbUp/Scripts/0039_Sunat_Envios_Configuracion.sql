-- Delivery state of each comprobante towards the billing API and the billing credentials of each company
BEGIN TRY
    BEGIN TRAN;
    IF OBJECT_ID('SUNAT_Envios', 'U') IS NULL
        CREATE TABLE SUNAT_Envios (
            Envio_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_SUNAT_Envios PRIMARY KEY,
            TenantId UNIQUEIDENTIFIER NOT NULL,
            ComprobanteId UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_SUNAT_Envios_Comprobante REFERENCES SUNAT_Comprobantes_Emitidos(Comprobante_ID),
            ExternalId NVARCHAR(64) NOT NULL,
            Ruta NVARCHAR(100) NOT NULL,
            PayloadJson NVARCHAR(MAX) NOT NULL,
            DocumentType CHAR(2) NOT NULL,
            Series CHAR(4) NOT NULL,
            Number INT NOT NULL,
            DocumentoApiId UNIQUEIDENTIFIER NULL,
            Estado NVARCHAR(20) NOT NULL CONSTRAINT CHK_SUNAT_Envios_Estado
                CHECK (Estado IN ('Pendiente', 'EnProceso', 'Aceptado', 'Observado', 'Rechazado', 'Fallido', 'BajaEnCurso', 'DadoDeBaja')),
            Intentos INT NOT NULL,
            IntentosTotales INT NOT NULL,
            ProximoIntentoUtc DATETIME2(3) NOT NULL,
            UltimoCodigo NVARCHAR(100) NULL,
            EsBaja BIT NOT NULL CONSTRAINT DF_SUNAT_Envios_EsBaja DEFAULT 0,
            FullNumber NVARCHAR(20) NULL,
            DigestValue NVARCHAR(100) NULL,
            SunatCode NVARCHAR(10) NULL,
            SunatMessage NVARCHAR(500) NULL,
            WarningsJson NVARCHAR(MAX) NULL,
            SentAtUtc DATETIME2(3) NULL,
            AcceptedAtUtc DATETIME2(3) NULL,
            CreatedAt DATETIMEOFFSET NOT NULL CONSTRAINT DF_SUNAT_Envios_CreatedAt DEFAULT SYSUTCDATETIME(),
            CreatedBy NVARCHAR(100) NULL,
            LastModifiedAt DATETIMEOFFSET NULL,
            LastModifiedBy NVARCHAR(100) NULL,
            IsDeleted BIT NOT NULL CONSTRAINT DF_SUNAT_Envios_IsDeleted DEFAULT 0,
            DeletedAt DATETIMEOFFSET NULL,
            DeletedBy NVARCHAR(100) NULL
        );

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_SUNAT_Envios_Comprobante' AND object_id = OBJECT_ID('SUNAT_Envios'))
        CREATE UNIQUE INDEX UX_SUNAT_Envios_Comprobante ON SUNAT_Envios (ComprobanteId);
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_SUNAT_Envios_Tenant_ExternalId' AND object_id = OBJECT_ID('SUNAT_Envios'))
        CREATE UNIQUE INDEX UX_SUNAT_Envios_Tenant_ExternalId ON SUNAT_Envios (TenantId, ExternalId);
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SUNAT_Envios_Cola' AND object_id = OBJECT_ID('SUNAT_Envios'))
        CREATE INDEX IX_SUNAT_Envios_Cola ON SUNAT_Envios (TenantId, Estado, ProximoIntentoUtc);
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO

BEGIN TRY
    BEGIN TRAN;
    IF OBJECT_ID('SUNAT_Configuracion', 'U') IS NULL
        CREATE TABLE SUNAT_Configuracion (
            Configuracion_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_SUNAT_Configuracion PRIMARY KEY,
            TenantId UNIQUEIDENTIFIER NOT NULL,
            Habilitado BIT NOT NULL,
            ApiKeyCifrada NVARCHAR(1000) NOT NULL,
            WebhookSecretCifrado NVARCHAR(1000) NULL,
            DesdeUtc DATETIME2(3) NOT NULL,
            CreatedAt DATETIMEOFFSET NOT NULL CONSTRAINT DF_SUNAT_Configuracion_CreatedAt DEFAULT SYSUTCDATETIME(),
            CreatedBy NVARCHAR(100) NULL,
            LastModifiedAt DATETIMEOFFSET NULL,
            LastModifiedBy NVARCHAR(100) NULL,
            IsDeleted BIT NOT NULL CONSTRAINT DF_SUNAT_Configuracion_IsDeleted DEFAULT 0,
            DeletedAt DATETIMEOFFSET NULL,
            DeletedBy NVARCHAR(100) NULL
        );

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_SUNAT_Configuracion_Tenant' AND object_id = OBJECT_ID('SUNAT_Configuracion'))
        CREATE UNIQUE INDEX UX_SUNAT_Configuracion_Tenant ON SUNAT_Configuracion (TenantId);
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO

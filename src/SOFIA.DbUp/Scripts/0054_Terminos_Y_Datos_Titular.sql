-- Who operates the platform (published in the legal pages) and the evidence of each company accepting them
IF OBJECT_ID('Plataforma_Datos_Titular', 'U') IS NULL
    CREATE TABLE [Plataforma_Datos_Titular] (
        [Titular_ID] UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_Plataforma_Datos_Titular_ID DEFAULT NEWSEQUENTIALID() CONSTRAINT PK_Plataforma_Datos_Titular PRIMARY KEY,
        [Razon_Social] NVARCHAR(200) NOT NULL,
        [RUC] VARCHAR(11) NULL,
        [Domicilio] NVARCHAR(300) NOT NULL,
        [Correo] NVARCHAR(254) NOT NULL,
        [Telefono] VARCHAR(15) NOT NULL,
        [TenantId] UNIQUEIDENTIFIER NULL,
        [CreatedAt] DATETIMEOFFSET NOT NULL CONSTRAINT DF_Plataforma_Datos_Titular_CreatedAt DEFAULT SYSDATETIMEOFFSET(),
        [CreatedBy] NVARCHAR(100) NULL,
        [LastModifiedAt] DATETIMEOFFSET NULL,
        [LastModifiedBy] NVARCHAR(100) NULL,
        [IsDeleted] BIT NOT NULL CONSTRAINT DF_Plataforma_Datos_Titular_IsDeleted DEFAULT 0,
        [DeletedAt] DATETIMEOFFSET NULL,
        [DeletedBy] NVARCHAR(100) NULL
    );
GO

IF OBJECT_ID('Terminos_Aceptaciones', 'U') IS NULL
    CREATE TABLE [Terminos_Aceptaciones] (
        [Aceptacion_ID] UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_Terminos_Aceptaciones_ID DEFAULT NEWSEQUENTIALID() CONSTRAINT PK_Terminos_Aceptaciones PRIMARY KEY,
        [Cuenta_ID] UNIQUEIDENTIFIER NOT NULL,
        [Usuario] NVARCHAR(50) NOT NULL,
        [Version] VARCHAR(20) NOT NULL,
        [Aceptado_En] DATETIMEOFFSET NOT NULL,
        [Direccion_IP] VARCHAR(45) NULL,
        [TenantId] UNIQUEIDENTIFIER NULL,
        [CreatedAt] DATETIMEOFFSET NOT NULL CONSTRAINT DF_Terminos_Aceptaciones_CreatedAt DEFAULT SYSDATETIMEOFFSET(),
        [CreatedBy] NVARCHAR(100) NULL,
        [LastModifiedAt] DATETIMEOFFSET NULL,
        [LastModifiedBy] NVARCHAR(100) NULL,
        [IsDeleted] BIT NOT NULL CONSTRAINT DF_Terminos_Aceptaciones_IsDeleted DEFAULT 0,
        [DeletedAt] DATETIMEOFFSET NULL,
        [DeletedBy] NVARCHAR(100) NULL
    );
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'UX_Terminos_Aceptaciones')
    CREATE UNIQUE INDEX UX_Terminos_Aceptaciones ON [Terminos_Aceptaciones] ([TenantId], [Version]);
GO

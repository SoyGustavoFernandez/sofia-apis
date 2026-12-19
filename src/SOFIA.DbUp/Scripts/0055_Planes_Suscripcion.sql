-- Subscription plans: every existing company moves to cadena (3), with per-company overrides and an AI reading counter
IF COL_LENGTH('Empresas', 'Plan') IS NULL
BEGIN
    ALTER TABLE Empresas ADD
        [Plan] INT NOT NULL CONSTRAINT DF_Empresas_Plan DEFAULT 1,
        LimiteSucursales INT NULL,
        LimiteUsuarios INT NULL,
        LimiteLecturasIa INT NULL,
        InicioCicloLecturas DATETIMEOFFSET NULL,
        LecturasExtra INT NOT NULL CONSTRAINT DF_Empresas_LecturasExtra DEFAULT 0,
        LecturasExtraPeriodo DATETIMEOFFSET NULL;
    -- Deferred so the new column exists, and inside the guard so a re-run never overrides a chosen plan
    EXEC('UPDATE Empresas SET [Plan] = 3');
END
GO
-- Companies already paying start their first 30-day reading cycle now
UPDATE Empresas SET InicioCicloLecturas = SYSDATETIMEOFFSET() WHERE Estado = 1 AND InicioCicloLecturas IS NULL;
GO
IF OBJECT_ID('Empresas_Lecturas_IA', 'U') IS NULL
    CREATE TABLE Empresas_Lecturas_IA (
        Empresa_ID UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_Empresas_Lecturas_IA_Empresas REFERENCES Empresas (Empresa_ID),
        Periodo_Inicio DATETIMEOFFSET NOT NULL,
        Cantidad INT NOT NULL CONSTRAINT CK_Empresas_Lecturas_IA_Cantidad CHECK (Cantidad >= 0),
        CONSTRAINT PK_Empresas_Lecturas_IA PRIMARY KEY (Empresa_ID, Periodo_Inicio)
    );
GO

-- AI prescription reading is off until a company admin accepts that the image is sent to Google
IF COL_LENGTH('Empresas', 'AnalisisRecetaIaActivadoEn') IS NULL
    ALTER TABLE Empresas ADD
        AnalisisRecetaIaActivadoEn DATETIMEOFFSET NULL,
        AnalisisRecetaIaActivadoPor NVARCHAR(100) NULL;
GO

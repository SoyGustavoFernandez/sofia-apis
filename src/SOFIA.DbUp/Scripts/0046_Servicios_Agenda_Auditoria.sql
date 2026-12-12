-- Audit and soft-delete columns that the entity maps and the first script never created
BEGIN TRY
    BEGIN TRAN;
    IF COL_LENGTH('Servicios_Agenda', 'LastModifiedAt') IS NULL
        ALTER TABLE Servicios_Agenda ADD LastModifiedAt DATETIMEOFFSET NULL;
    IF COL_LENGTH('Servicios_Agenda', 'LastModifiedBy') IS NULL
        ALTER TABLE Servicios_Agenda ADD LastModifiedBy VARCHAR(100) NULL;
    IF COL_LENGTH('Servicios_Agenda', 'DeletedAt') IS NULL
        ALTER TABLE Servicios_Agenda ADD DeletedAt DATETIMEOFFSET NULL;
    IF COL_LENGTH('Servicios_Agenda', 'DeletedBy') IS NULL
        ALTER TABLE Servicios_Agenda ADD DeletedBy VARCHAR(100) NULL;
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO

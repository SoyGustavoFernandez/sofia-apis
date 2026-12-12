-- Audit and soft-delete columns that the entity maps and the first script never created
BEGIN TRY
    BEGIN TRAN;
    IF COL_LENGTH('Sistema_Notificaciones_Internas', 'CreatedBy') IS NULL
        ALTER TABLE Sistema_Notificaciones_Internas ADD CreatedBy VARCHAR(100) NULL;
    IF COL_LENGTH('Sistema_Notificaciones_Internas', 'LastModifiedAt') IS NULL
        ALTER TABLE Sistema_Notificaciones_Internas ADD LastModifiedAt DATETIMEOFFSET NULL;
    IF COL_LENGTH('Sistema_Notificaciones_Internas', 'LastModifiedBy') IS NULL
        ALTER TABLE Sistema_Notificaciones_Internas ADD LastModifiedBy VARCHAR(100) NULL;
    IF COL_LENGTH('Sistema_Notificaciones_Internas', 'DeletedAt') IS NULL
        ALTER TABLE Sistema_Notificaciones_Internas ADD DeletedAt DATETIMEOFFSET NULL;
    IF COL_LENGTH('Sistema_Notificaciones_Internas', 'DeletedBy') IS NULL
        ALTER TABLE Sistema_Notificaciones_Internas ADD DeletedBy VARCHAR(100) NULL;
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO

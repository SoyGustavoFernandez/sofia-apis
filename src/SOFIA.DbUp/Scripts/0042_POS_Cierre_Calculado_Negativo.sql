-- The expected closing cash can be negative when more cash left the drawer than entered it, so only opening and declared amounts keep the non-negative check
BEGIN TRY
    BEGIN TRAN;
    ALTER TABLE POS_Sesiones_Caja DROP CONSTRAINT IF EXISTS CHK_POS_Sesiones_Caja_Montos;
    ALTER TABLE POS_Sesiones_Caja ADD CONSTRAINT CHK_POS_Sesiones_Caja_Montos CHECK (Monto_Apertura_Efectivo >= 0 AND Monto_Cierre_Declarado >= 0);
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
GO
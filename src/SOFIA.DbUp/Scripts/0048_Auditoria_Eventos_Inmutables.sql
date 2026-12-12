-- Security events are evidence: they can be inserted but never changed or removed
CREATE OR ALTER TRIGGER dbo.TR_Auditoria_Eventos_Inmutables
ON dbo.Auditoria_Eventos_Seguridad
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
        THROW 51048, 'Security audit events cannot be updated or deleted.', 1;
END;
GO

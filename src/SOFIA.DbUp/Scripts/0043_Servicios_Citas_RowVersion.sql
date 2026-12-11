-- Optimistic concurrency on appointments so two sales cannot collect the same one at once
IF COL_LENGTH('Servicios_Citas', 'RowVersion') IS NULL
    ALTER TABLE Servicios_Citas ADD RowVersion ROWVERSION NOT NULL;
GO
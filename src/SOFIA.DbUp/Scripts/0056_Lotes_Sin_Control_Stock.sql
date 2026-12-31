-- Lots that back products sold before their inventory is loaded
IF COL_LENGTH('Lotes_Inventario', 'Sin_Control_Stock') IS NULL
    ALTER TABLE Lotes_Inventario ADD Sin_Control_Stock BIT NOT NULL CONSTRAINT DF_Lotes_Sin_Control_Stock DEFAULT 0;
GO

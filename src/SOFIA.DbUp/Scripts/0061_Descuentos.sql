-- Line discounts on sales and the company cap
IF COL_LENGTH('Ventas_Detalle', 'Precio_Lista') IS NULL
    ALTER TABLE Ventas_Detalle ADD Precio_Lista DECIMAL(10,2) NULL, Descuento_Motivo NVARCHAR(100) NULL;
GO
IF COL_LENGTH('Empresas', 'Descuento_Maximo_Porcentaje') IS NULL
    ALTER TABLE Empresas ADD Descuento_Maximo_Porcentaje DECIMAL(5,2) NOT NULL CONSTRAINT DF_Empresas_Descuento_Maximo DEFAULT 10;
GO

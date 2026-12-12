-- One open price per supplier and product, so two concurrent registrations cannot both stay open
CREATE UNIQUE INDEX UX_Historial_Precios_Prov_Abierto ON Historial_Precios_Prov (Proveedor_ID, Producto_ID) WHERE Fecha_Fin_Vigencia IS NULL AND IsDeleted = 0;
GO

-- Adds the missing foreign keys and state checks; NOCHECK enforces new rows without failing a deploy on old rows
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Servicios_Citas_Sucursal')
    ALTER TABLE Servicios_Citas WITH NOCHECK ADD CONSTRAINT FK_Servicios_Citas_Sucursal FOREIGN KEY (Sucursal_ID) REFERENCES Sucursales(Sucursal_ID);
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Servicios_Citas_Lote')
    ALTER TABLE Servicios_Citas WITH NOCHECK ADD CONSTRAINT FK_Servicios_Citas_Lote FOREIGN KEY (Lote_ID) REFERENCES Lotes_Inventario(Lote_ID);
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Servicios_Citas_VentaPrevia')
    ALTER TABLE Servicios_Citas WITH NOCHECK ADD CONSTRAINT FK_Servicios_Citas_VentaPrevia FOREIGN KEY (VentaPrevia_ID) REFERENCES Ventas_Cabecera(Transaccion_ID);
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Servicios_Citas_Venta')
    ALTER TABLE Servicios_Citas WITH NOCHECK ADD CONSTRAINT FK_Servicios_Citas_Venta FOREIGN KEY (VentaId) REFERENCES Ventas_Cabecera(Transaccion_ID);
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CHK_Servicios_Citas_Estado')
    ALTER TABLE Servicios_Citas WITH NOCHECK ADD CONSTRAINT CHK_Servicios_Citas_Estado CHECK ([Estado] BETWEEN 0 AND 3);
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CHK_Servicios_Citas_Origen')
    ALTER TABLE Servicios_Citas WITH NOCHECK ADD CONSTRAINT CHK_Servicios_Citas_Origen CHECK ([Origen] IS NULL OR [Origen] BETWEEN 0 AND 2);
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Plataforma_Avisos_Enviados_Empresa')
    ALTER TABLE Plataforma_Avisos_Enviados WITH NOCHECK ADD CONSTRAINT FK_Plataforma_Avisos_Enviados_Empresa FOREIGN KEY (Empresa_ID) REFERENCES Empresas(Empresa_ID);
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SUNAT_Envios_Empresa')
    ALTER TABLE SUNAT_Envios WITH NOCHECK ADD CONSTRAINT FK_SUNAT_Envios_Empresa FOREIGN KEY (TenantId) REFERENCES Empresas(Empresa_ID);
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SUNAT_Configuracion_Empresa')
    ALTER TABLE SUNAT_Configuracion WITH NOCHECK ADD CONSTRAINT FK_SUNAT_Configuracion_Empresa FOREIGN KEY (TenantId) REFERENCES Empresas(Empresa_ID);
GO

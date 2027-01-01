using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using SOFIA.Domain.Entities;

namespace SOFIA.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DatabaseFacade Database { get; }
    Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginStockTransactionAsync(CancellationToken cancellationToken);
    DbSet<Empresa> Empresas { get; }
    DbSet<Sucursal> Sucursales { get; }
    DbSet<Empleado> Empleados { get; }
    DbSet<UnidadMedida> UnidadesMedida { get; }
    DbSet<Laboratorio> Laboratorios { get; }
    DbSet<IngredienteActivo> IngredientesActivos { get; }
    DbSet<Medicamento> Medicamentos { get; }
    DbSet<JerarquiaUoM> JerarquiasUoM { get; }
    DbSet<PresentacionVenta> PresentacionesVenta { get; }
    DbSet<FormulacionClinica> FormulacionesClinicas { get; }
    DbSet<Cuenta> Cuentas { get; }
    DbSet<Rol> Roles { get; }
    DbSet<PermisoRol> PermisosRol { get; }
    DbSet<CuentaRol> CuentasRoles { get; }
    DbSet<CuentaSucursal> CuentasSucursales { get; }
    DbSet<RolSucursal> RolesSucursales { get; }
    DbSet<LoteInventario> LotesInventario { get; }
    DbSet<InventarioSucursal> LotesEnSucursal { get; }
    DbSet<Venta> Ventas { get; }
    DbSet<DetalleVenta> DetallesVenta { get; }
    DbSet<Transferencia> Transferencias { get; }
    DbSet<LineaSolicitudTransferencia> LineasSolicitudTransferencia { get; }
    DbSet<DetalleTransferencia> DetallesTransferencia { get; }
    DbSet<ProveedorDistribuidor> Proveedores { get; }
    DbSet<OrdenCompra> OrdenesCompra { get; }
    DbSet<OrdenCompraDetalle> OrdenesCompraDetalle { get; }
    DbSet<RecepcionCompra> RecepcionesCompra { get; }
    DbSet<StockMinimo> StocksMinimos { get; }
    DbSet<CuentaPorPagar> CuentasPorPagar { get; }
    DbSet<PagoProveedor> PagosProveedor { get; }
    DbSet<DevolucionProveedor> DevolucionesProveedor { get; }
    DbSet<HistorialPrecioProveedor> HistorialPreciosProveedor { get; }
    DbSet<PacienteCliente> Pacientes { get; }
    DbSet<ProfesionalSalud> ProfesionalesSalud { get; }
    DbSet<RecetaMedica> Recetas { get; }
    DbSet<PosSesionCaja> POSSesionesCaja { get; }
    DbSet<VentaPago> VentasPagos { get; }
    DbSet<AseguradoraMedica> Aseguradoras { get; }
    DbSet<VentaReclamoSeguro> VentasReclamosSeguro { get; }
    DbSet<DespachoDelivery> DespachosDelivery { get; }
    DbSet<ServicioClinicoInmunizacion> ServiciosClinicosInmunizacion { get; }
    DbSet<ServicioAgenda> ServiciosAgenda { get; }
    DbSet<DevolucionCabecera> Devoluciones { get; }
    DbSet<DevolucionDetalle> DetallesDevolucion { get; }
    DbSet<DigemidCatalogoProducto> DigemidCatalogoProductos { get; }
    DbSet<DigemidInventarioCuarentena> DigemidInventarioCuarentena { get; }
    DbSet<DigemidActaDestruccion> DIGEMIDActasDestruccion { get; }
    DbSet<DigemidActaDetalle> DIGEMIDActasDetalle { get; }
    DbSet<MagistralOrdenProduccion> MagistralesOrdenesProduccion { get; }
    DbSet<MagistralConsumoInsumo> MagistralesConsumosInsumo { get; }
    DbSet<SunatSerieFiscal> SUNATSeriesFiscales { get; }
    DbSet<SunatComprobanteEmitido> SUNATComprobantesEmitidos { get; }
    DbSet<SunatEnvio> SUNATEnvios { get; }
    DbSet<SunatTenantConfig> SUNATConfiguraciones { get; }
    DbSet<AuditoriaEventoSeguridad> AuditoriasEventosSeguridad { get; }
    DbSet<SistemaOutboxEvento> SistemaOutboxEventos { get; }
    DbSet<RegistroPrivacidadPresidio> RegistrosPrivacidadPresidio { get; }
    DbSet<RecetaDigitalizadaIA> RecetasDigitalizadasIA { get; }
    DbSet<SistemaNotificacionInterna> SistemaNotificacionesInternas { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<PlataformaConfiguracionPago> PlataformaConfiguracionesPago { get; }
    DbSet<PlataformaDatosTitular> PlataformaDatosTitulares { get; }
    DbSet<AceptacionTerminos> AceptacionesTerminos { get; }
    DbSet<AvisoEnviado> AvisosEnviados { get; }
    DbSet<ServicioCatalogo> ServiciosCatalogo { get; }
    DbSet<CitaServicio> CitasServicio { get; }
    DbSet<VentaServicio> VentasServicios { get; }

    DbSet<LecturaIaPeriodo> LecturasIaPeriodos { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    // Detaches every tracked entity, so a long running job can carry on after a failed save
    void DescartarCambios();

    // Atomic "increment and return the new value" for SunatSerieFiscal.CorrelativoActual — a read-then-write from the Application layer would race under concurrent requests.
    Task<int> IncrementarCorrelativoSunatAsync(Guid serieId, CancellationToken cancellationToken);

    // Update lock on the company row, held until the surrounding transaction ends
    Task BloquearEmpresaAsync(Guid empresaId, CancellationToken cancellationToken);

    // Atomically takes one AI reading of the period; false when the limit is already reached
    Task<bool> ReservarLecturaIaAsync(Guid empresaId, DateTimeOffset periodoInicio, int limite, CancellationToken cancellationToken);

    Task DevolverLecturaIaAsync(Guid empresaId, DateTimeOffset periodoInicio, CancellationToken cancellationToken);
}

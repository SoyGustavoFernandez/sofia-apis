using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SOFIA.Application.Common.Interfaces;
using SOFIA.Application.Common.Models;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ICurrentUser currentUser)
    : DbContext(options), IApplicationDbContext
{
    public Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginStockTransactionAsync(CancellationToken cancellationToken) =>
        Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);

    public DbSet<Empresa> Empresas => Set<Empresa>();
    public DbSet<Sucursal> Sucursales => Set<Sucursal>();
    public DbSet<Empleado> Empleados => Set<Empleado>();
    public DbSet<UnidadMedida> UnidadesMedida => Set<UnidadMedida>();
    public DbSet<Laboratorio> Laboratorios => Set<Laboratorio>();
    public DbSet<IngredienteActivo> IngredientesActivos => Set<IngredienteActivo>();
    public DbSet<Medicamento> Medicamentos => Set<Medicamento>();
    public DbSet<JerarquiaUoM> JerarquiasUoM => Set<JerarquiaUoM>();
    public DbSet<PresentacionVenta> PresentacionesVenta => Set<PresentacionVenta>();
    public DbSet<FormulacionClinica> FormulacionesClinicas => Set<FormulacionClinica>();
    public DbSet<Cuenta> Cuentas => Set<Cuenta>();
    public DbSet<Rol> Roles => Set<Rol>();
    public DbSet<PermisoRol> PermisosRol => Set<PermisoRol>();
    public DbSet<CuentaRol> CuentasRoles => Set<CuentaRol>();
    public DbSet<CuentaSucursal> CuentasSucursales => Set<CuentaSucursal>();
    public DbSet<RolSucursal> RolesSucursales => Set<RolSucursal>();
    public DbSet<LoteInventario> LotesInventario => Set<LoteInventario>();
    public DbSet<InventarioSucursal> LotesEnSucursal => Set<InventarioSucursal>();
    public DbSet<Venta> Ventas => Set<Venta>();
    public DbSet<DetalleVenta> DetallesVenta => Set<DetalleVenta>();
    public DbSet<Transferencia> Transferencias => Set<Transferencia>();
    public DbSet<LineaSolicitudTransferencia> LineasSolicitudTransferencia => Set<LineaSolicitudTransferencia>();
    public DbSet<DetalleTransferencia> DetallesTransferencia => Set<DetalleTransferencia>();
    public DbSet<ProveedorDistribuidor> Proveedores => Set<ProveedorDistribuidor>();
    public DbSet<OrdenCompra> OrdenesCompra => Set<OrdenCompra>();
    public DbSet<OrdenCompraDetalle> OrdenesCompraDetalle => Set<OrdenCompraDetalle>();
    public DbSet<RecepcionCompra> RecepcionesCompra => Set<RecepcionCompra>();
    public DbSet<StockMinimo> StocksMinimos => Set<StockMinimo>();
    public DbSet<CuentaPorPagar> CuentasPorPagar => Set<CuentaPorPagar>();
    public DbSet<PagoProveedor> PagosProveedor => Set<PagoProveedor>();
    public DbSet<DevolucionProveedor> DevolucionesProveedor => Set<DevolucionProveedor>();
    public DbSet<HistorialPrecioProveedor> HistorialPreciosProveedor => Set<HistorialPrecioProveedor>();
    public DbSet<PacienteCliente> Pacientes => Set<PacienteCliente>();
    public DbSet<ProfesionalSalud> ProfesionalesSalud => Set<ProfesionalSalud>();
    public DbSet<RecetaMedica> Recetas => Set<RecetaMedica>();
    public DbSet<PosSesionCaja> POSSesionesCaja => Set<PosSesionCaja>();
    public DbSet<VentaPago> VentasPagos => Set<VentaPago>();
    public DbSet<AseguradoraMedica> Aseguradoras => Set<AseguradoraMedica>();
    public DbSet<VentaReclamoSeguro> VentasReclamosSeguro => Set<VentaReclamoSeguro>();
    public DbSet<DespachoDelivery> DespachosDelivery => Set<DespachoDelivery>();
    public DbSet<ServicioClinicoInmunizacion> ServiciosClinicosInmunizacion => Set<ServicioClinicoInmunizacion>();
    public DbSet<ServicioAgenda> ServiciosAgenda => Set<ServicioAgenda>();
    public DbSet<DevolucionCabecera> Devoluciones => Set<DevolucionCabecera>();
    public DbSet<DevolucionDetalle> DetallesDevolucion => Set<DevolucionDetalle>();
    public DbSet<DigemidCatalogoProducto> DigemidCatalogoProductos => Set<DigemidCatalogoProducto>();
    public DbSet<DigemidInventarioCuarentena> DigemidInventarioCuarentena => Set<DigemidInventarioCuarentena>();
    public DbSet<DigemidActaDestruccion> DIGEMIDActasDestruccion => Set<DigemidActaDestruccion>();
    public DbSet<DigemidActaDetalle> DIGEMIDActasDetalle => Set<DigemidActaDetalle>();
    public DbSet<MagistralOrdenProduccion> MagistralesOrdenesProduccion => Set<MagistralOrdenProduccion>();
    public DbSet<MagistralConsumoInsumo> MagistralesConsumosInsumo => Set<MagistralConsumoInsumo>();
    public DbSet<SunatSerieFiscal> SUNATSeriesFiscales => Set<SunatSerieFiscal>();
    public DbSet<SunatComprobanteEmitido> SUNATComprobantesEmitidos => Set<SunatComprobanteEmitido>();
    public DbSet<SunatEnvio> SUNATEnvios => Set<SunatEnvio>();
    public DbSet<SunatTenantConfig> SUNATConfiguraciones => Set<SunatTenantConfig>();
    public DbSet<AuditoriaEventoSeguridad> AuditoriasEventosSeguridad => Set<AuditoriaEventoSeguridad>();
    public DbSet<SistemaOutboxEvento> SistemaOutboxEventos => Set<SistemaOutboxEvento>();
    public DbSet<RegistroPrivacidadPresidio> RegistrosPrivacidadPresidio => Set<RegistroPrivacidadPresidio>();
    public DbSet<RecetaDigitalizadaIA> RecetasDigitalizadasIA => Set<RecetaDigitalizadaIA>();
    public DbSet<SistemaNotificacionInterna> SistemaNotificacionesInternas => Set<SistemaNotificacionInterna>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PlataformaConfiguracionPago> PlataformaConfiguracionesPago => Set<PlataformaConfiguracionPago>();
    public DbSet<PlataformaDatosTitular> PlataformaDatosTitulares => Set<PlataformaDatosTitular>();
    public DbSet<AceptacionTerminos> AceptacionesTerminos => Set<AceptacionTerminos>();
    public DbSet<AvisoEnviado> AvisosEnviados => Set<AvisoEnviado>();
    public DbSet<ServicioCatalogo> ServiciosCatalogo => Set<ServicioCatalogo>();
    public DbSet<CitaServicio> CitasServicio => Set<CitaServicio>();
    public DbSet<VentaServicio> VentasServicios => Set<VentaServicio>();

    public DbSet<LecturaIaPeriodo> LecturasIaPeriodos => Set<LecturaIaPeriodo>();

    private Guid? CurrentEmpresaId =>
        Guid.TryParse(currentUser.EmpresaId, out var id) ? id : null;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQL Server returns DateTime with Kind=Unspecified; tag all as UTC so JSON serializer adds 'Z'
        _ = configurationBuilder.Properties<DateTime>()
            .HaveConversion<UtcDateTimeConverter>();
        _ = configurationBuilder.Properties<DateTime?>()
            .HaveConversion<UtcNullableDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        _ = modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
            .Where(e => typeof(Domain.Common.BaseEntity).IsAssignableFrom(e.ClrType) && !e.IsOwned()))
        {
            ApplyTenantFilter(modelBuilder, entityType.ClrType);
        }

        base.OnModelCreating(modelBuilder);
    }

    private void ApplyTenantFilter(ModelBuilder modelBuilder, Type clrType)
    {
        var parameter = Expression.Parameter(clrType, "e");

        var notDeleted = Expression.Not(Expression.Property(parameter, nameof(Domain.Common.BaseEntity.IsDeleted)));
        _ = modelBuilder.Entity(clrType).HasQueryFilter(QueryFilters.SoftDelete, Expression.Lambda(notDeleted, parameter));

        // Strict isolation: no tenant in context (anonymous/background) or NULL TenantId rows match nothing
        var tenantId = Expression.Property(parameter, nameof(Domain.Common.BaseEntity.TenantId));
        var nullGuid = Expression.Constant(null, typeof(Guid?));

        Expression<Func<Guid?>> captureEmpresaId = () => CurrentEmpresaId;
        var empresaIdExpr = captureEmpresaId.Body;

        var empresaIsKnown = Expression.NotEqual(empresaIdExpr, nullGuid);
        var tenantsMatch = Expression.Equal(tenantId, empresaIdExpr);
        var tenantCheck = Expression.AndAlso(empresaIsKnown, tenantsMatch);

        // Shared reference data (NULL TenantId) stays readable by every company
        if (typeof(Domain.Common.IGlobalReadEntity).IsAssignableFrom(clrType))
        {
            tenantCheck = Expression.OrElse(Expression.Equal(tenantId, nullGuid), tenantCheck);
        }

        _ = modelBuilder.Entity(clrType).HasQueryFilter(QueryFilters.Tenant, Expression.Lambda(tenantCheck, parameter));
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Persist domain events as outbox entries before saving
        var domainEvents = ChangeTracker.Entries<Domain.Common.BaseEntity>()
            .SelectMany(e => e.Entity.DomainEvents)
            .ToList();

        foreach (var domainEvent in domainEvents)
        {
            var outboxResult = SistemaOutboxEvento.Create(
                domainEvent.GetType().FullName!,
                JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
                false, null, null);

            if (outboxResult.IsSuccess)
            {
                _ = SistemaOutboxEventos.Add(outboxResult.Value);
            }
        }

        foreach (var entry in ChangeTracker.Entries<Domain.Common.IAuditableEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    AssignTenant(entry);
                    entry.Entity.CreatedBy = currentUser.Name ?? "SYSTEM";
                    entry.Entity.CreatedAt = DateTimeOffset.UtcNow;
                    break;
                case EntityState.Modified:
                    entry.Entity.LastModifiedBy = currentUser.Name ?? "SYSTEM";
                    entry.Entity.LastModifiedAt = DateTimeOffset.UtcNow;
                    break;
                case EntityState.Deleted:
                    entry.State = EntityState.Modified;
                    entry.Entity.DeletedBy = currentUser.Name ?? "SYSTEM";
                    entry.Entity.DeletedAt = DateTimeOffset.UtcNow;
                    entry.Entity.IsDeleted = true;
                    break;
                case EntityState.Detached:
                    break;
                case EntityState.Unchanged:
                    break;
                default:
                    break;
            }
        }

        foreach (var entry in ChangeTracker.Entries<Domain.Common.BaseEntity>())
        {
            entry.Entity.ClearDomainEvents();
        }

        return await base.SaveChangesAsync(cancellationToken);
    }

    private void AssignTenant(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<Domain.Common.IAuditableEntity> entry)
    {
        if (entry.Entity is not Domain.Common.BaseEntity || CurrentEmpresaId is null)
        {
            return;
        }

        // TenantId has a protected setter, so it is written through EF's change tracker
        var tenant = entry.Property(nameof(Domain.Common.BaseEntity.TenantId));
        tenant.CurrentValue ??= CurrentEmpresaId;
    }

    public void DescartarCambios() => ChangeTracker.Clear();

    public async Task<int> IncrementarCorrelativoSunatAsync(Guid serieId, CancellationToken cancellationToken)
    {
        // ToListAsync (not Single/First) — EF can't compose further SQL around an UPDATE ... OUTPUT statement.
        var rows = await Database
            .SqlQuery<int>($"UPDATE SUNAT_Series_Fiscales SET Correlativo_Actual = Correlativo_Actual + 1 OUTPUT INSERTED.Correlativo_Actual WHERE Serie_ID = {serieId}")
            .ToListAsync(cancellationToken);

        return rows.Single();
    }

    public async Task BloquearEmpresaAsync(Guid empresaId, CancellationToken cancellationToken) =>
        _ = await Database.ExecuteSqlAsync($"SELECT Empresa_ID FROM Empresas WITH (UPDLOCK, HOLDLOCK) WHERE Empresa_ID = {empresaId}", cancellationToken);

    public async Task<bool> ReservarLecturaIaAsync(Guid empresaId, DateTimeOffset periodoInicio, int limite, CancellationToken cancellationToken)
    {
        _ = await Database.ExecuteSqlAsync(
            $"INSERT INTO Empresas_Lecturas_IA (Empresa_ID, Periodo_Inicio, Cantidad) SELECT {empresaId}, {periodoInicio}, 0 WHERE NOT EXISTS (SELECT 1 FROM Empresas_Lecturas_IA WITH (UPDLOCK, HOLDLOCK) WHERE Empresa_ID = {empresaId} AND Periodo_Inicio = {periodoInicio})",
            cancellationToken);

        var filas = await Database.ExecuteSqlAsync(
            $"UPDATE Empresas_Lecturas_IA SET Cantidad = Cantidad + 1 WHERE Empresa_ID = {empresaId} AND Periodo_Inicio = {periodoInicio} AND Cantidad < {limite}",
            cancellationToken);

        return filas == 1;
    }

    public async Task DevolverLecturaIaAsync(Guid empresaId, DateTimeOffset periodoInicio, CancellationToken cancellationToken) =>
        _ = await Database.ExecuteSqlAsync(
            $"UPDATE Empresas_Lecturas_IA SET Cantidad = Cantidad - 1 WHERE Empresa_ID = {empresaId} AND Periodo_Inicio = {periodoInicio} AND Cantidad > 0",
            cancellationToken);
}

sealed file class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : v.ToUniversalTime(),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

sealed file class UtcNullableDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
    v => v == null ? null : DateTimeUtcHelper.ToUtc(v.Value),
    v => v == null ? null : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc));

static file class DateTimeUtcHelper
{
    internal static DateTime ToUtc(DateTime v) =>
        v.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : v.ToUniversalTime();
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public sealed class CuentaPorPagarConfiguration : IEntityTypeConfiguration<CuentaPorPagar>
{
    public void Configure(EntityTypeBuilder<CuentaPorPagar> builder)
    {
        _ = builder.ToTable("Cuentas_Por_Pagar");
        _ = builder.HasKey(x => x.Id);
        _ = builder.Property(x => x.Id).HasColumnName("Cuenta_Por_Pagar_ID").ValueGeneratedNever();
        _ = builder.Property(x => x.ProveedorId).HasColumnName("Proveedor_ID");
        _ = builder.Property(x => x.SucursalId).HasColumnName("Sucursal_ID");
        _ = builder.Property(x => x.OrdenId).HasColumnName("Orden_ID");
        _ = builder.Property(x => x.RecepcionId).HasColumnName("Recepcion_ID");
        _ = builder.Property(x => x.Documento).HasColumnName("Documento").HasMaxLength(OrdenCompra.DocumentoMaxLength);
        _ = builder.Property(x => x.Monto).HasColumnName("Monto").HasPrecision(12, 2);
        _ = builder.Property(x => x.MontoPagado).HasColumnName("Monto_Pagado").HasPrecision(12, 2);
        _ = builder.Property(x => x.MontoAcreditado).HasColumnName("Monto_Acreditado").HasPrecision(12, 2);
        _ = builder.Property(x => x.FechaEmision).HasColumnName("Fecha_Emision");
        _ = builder.Property(x => x.FechaVencimiento).HasColumnName("Fecha_Vencimiento");
        _ = builder.Property(x => x.RowVersion).IsRowVersion();
        _ = builder.Ignore(x => x.Saldo);
        // Without the relationships EF may insert the payable before the reception it points to
        _ = builder.HasOne<RecepcionCompra>().WithMany().HasForeignKey(x => x.RecepcionId).OnDelete(DeleteBehavior.Restrict);
        _ = builder.HasOne<OrdenCompra>().WithMany().HasForeignKey(x => x.OrdenId).OnDelete(DeleteBehavior.Restrict);
        _ = builder.HasMany(x => x.Pagos).WithOne().HasForeignKey(x => x.CuentaPorPagarId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PagoProveedorConfiguration : IEntityTypeConfiguration<PagoProveedor>
{
    public void Configure(EntityTypeBuilder<PagoProveedor> builder)
    {
        _ = builder.ToTable("Pagos_Proveedor");
        _ = builder.HasKey(x => x.Id);
        _ = builder.Property(x => x.Id).HasColumnName("Pago_ID").ValueGeneratedNever();
        _ = builder.Property(x => x.CuentaPorPagarId).HasColumnName("Cuenta_Por_Pagar_ID");
        _ = builder.Property(x => x.Monto).HasColumnName("Monto").HasPrecision(12, 2);
        _ = builder.Property(x => x.Fecha).HasColumnName("Fecha");
        _ = builder.Property(x => x.Metodo).HasColumnName("Metodo").HasConversion<int>();
        _ = builder.Property(x => x.Referencia).HasColumnName("Referencia").HasMaxLength(PagoProveedor.ReferenciaMaxLength);
        _ = builder.Property(x => x.EmpleadoId).HasColumnName("Empleado_ID");
        _ = builder.Property(x => x.SesionId).HasColumnName("Sesion_ID");
        _ = builder.Property(x => x.AnuladoEn).HasColumnName("Anulado_En");
        _ = builder.Property(x => x.AnuladoPorId).HasColumnName("Anulado_Por_ID");
    }
}

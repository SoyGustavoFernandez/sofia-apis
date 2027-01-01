using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public sealed class DevolucionProveedorConfiguration : IEntityTypeConfiguration<DevolucionProveedor>
{
    public void Configure(EntityTypeBuilder<DevolucionProveedor> builder)
    {
        _ = builder.ToTable("Devoluciones_Proveedor");
        _ = builder.HasKey(x => x.Id);
        _ = builder.Property(x => x.Id).HasColumnName("Devolucion_Proveedor_ID").ValueGeneratedNever();
        _ = builder.Property(x => x.OrdenId).HasColumnName("Orden_ID");
        _ = builder.Property(x => x.ProveedorId).HasColumnName("Proveedor_ID");
        _ = builder.Property(x => x.SucursalId).HasColumnName("Sucursal_ID");
        _ = builder.Property(x => x.EmpleadoId).HasColumnName("Empleado_ID");
        _ = builder.Property(x => x.Motivo).HasColumnName("Motivo").HasConversion<int>();
        _ = builder.Property(x => x.Notas).HasColumnName("Notas").HasMaxLength(DevolucionProveedor.NotasMaxLength);
        _ = builder.Property(x => x.Fecha).HasColumnName("Fecha");
        _ = builder.Property(x => x.Monto).HasColumnName("Monto").HasPrecision(12, 2);
        _ = builder.Property(x => x.SaldoFavor).HasColumnName("Saldo_Favor").HasPrecision(12, 2);
        _ = builder.HasOne<OrdenCompra>().WithMany().HasForeignKey(x => x.OrdenId).OnDelete(DeleteBehavior.Restrict);
        _ = builder.HasMany(x => x.Detalles).WithOne().HasForeignKey(x => x.DevolucionProveedorId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class DevolucionProveedorDetalleConfiguration : IEntityTypeConfiguration<DevolucionProveedorDetalle>
{
    public void Configure(EntityTypeBuilder<DevolucionProveedorDetalle> builder)
    {
        _ = builder.ToTable("Devoluciones_Proveedor_Detalle");
        _ = builder.HasKey(x => x.Id);
        _ = builder.Property(x => x.Id).HasColumnName("Devolucion_Detalle_ID").ValueGeneratedNever();
        _ = builder.Property(x => x.DevolucionProveedorId).HasColumnName("Devolucion_Proveedor_ID");
        _ = builder.Property(x => x.RecepcionDetalleId).HasColumnName("Recepcion_Detalle_ID");
        _ = builder.Property(x => x.LoteId).HasColumnName("Lote_ID");
        _ = builder.Property(x => x.ProductoNombre).HasColumnName("Producto_Nombre").HasMaxLength(255);
        _ = builder.Property(x => x.NumeroLote).HasColumnName("Numero_Lote").HasMaxLength(100);
        _ = builder.Property(x => x.CantidadBase).HasColumnName("Cantidad_Base").HasPrecision(12, 4);
        _ = builder.Property(x => x.CostoUnitarioBase).HasColumnName("Costo_Unitario_Base").HasPrecision(12, 4);
    }
}

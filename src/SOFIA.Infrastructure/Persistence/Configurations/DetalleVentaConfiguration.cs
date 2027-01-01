using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public class DetalleVentaConfiguration : IEntityTypeConfiguration<DetalleVenta>
{
    public void Configure(EntityTypeBuilder<DetalleVenta> builder)
    {
        _ = builder.ToTable("Ventas_Detalle");

        _ = builder.HasKey(x => x.Id);

        _ = builder.Property(x => x.Id)
            .HasColumnName("Detalle_ID");

        _ = builder.Property(x => x.VentaId)
            .HasColumnName("Transaccion_ID");

        _ = builder.Property(x => x.LoteId)
            .HasColumnName("Lote_ID");

        _ = builder.Property(x => x.RecetaId)
            .HasColumnName("Receta_ID");

        _ = builder.Property(x => x.CantidadVendida)
            .HasColumnName("Cantidad_Vendida")
            .HasPrecision(8, 2);

        _ = builder.Property(x => x.PrecioLista)
            .HasColumnName("Precio_Lista")
            .HasPrecision(10, 2);

        _ = builder.Property(x => x.DescuentoMotivo)
            .HasColumnName("Descuento_Motivo")
            .HasMaxLength(DetalleVenta.DescuentoMotivoMaxLength);

        _ = builder.Property(x => x.PrecioFijadoUnidad)
            .HasColumnName("Precio_Fijado_Unidad")
            .HasPrecision(10, 2);

        _ = builder.Property(x => x.CostoUnitarioHistorico)
            .HasColumnName("Costo_Unitario_Historico")
            .HasPrecision(10, 2);

        _ = builder.Property(x => x.PresentacionVentaId)
            .HasColumnName("Presentacion_ID");

        _ = builder.Property(x => x.CantidadEnPresentacion)
            .HasColumnName("Cantidad_En_Presentacion")
            .HasPrecision(12, 4);

        _ = builder.Property(x => x.AfectacionIgv)
            .HasConversion<string>()
            .HasColumnName("Afectacion_IGV")
            .HasMaxLength(10)
            .IsUnicode(false)
            .IsRequired();

        _ = builder.HasOne(x => x.Venta)
            .WithMany(v => v.Detalles)
            .HasForeignKey(x => x.VentaId)
            .OnDelete(DeleteBehavior.Cascade);

        _ = builder.HasOne(x => x.Lote)
            .WithMany()
            .HasForeignKey(x => x.LoteId)
            .OnDelete(DeleteBehavior.Restrict);

        _ = builder.HasOne(x => x.PresentacionVenta)
            .WithMany()
            .HasForeignKey(x => x.PresentacionVentaId)
            .OnDelete(DeleteBehavior.Restrict);

        // Sale lines are always read by sale
        _ = builder.HasIndex(x => x.VentaId)
            .HasDatabaseName("IX_Ventas_Detalle_Transaccion");

        _ = builder.ToTable(t =>
        {
            _ = t.HasCheckConstraint("CHK_Ventas_Detalle_Cantidad_Vendida", "[Cantidad_Vendida] > 0");
            _ = t.HasCheckConstraint("CHK_Ventas_Detalle_Precio_Fijado_Unidad", "[Precio_Fijado_Unidad] >= 0");
        });
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public sealed class StockMinimoConfiguration : IEntityTypeConfiguration<StockMinimo>
{
    public void Configure(EntityTypeBuilder<StockMinimo> builder)
    {
        _ = builder.ToTable("Stock_Minimos");
        _ = builder.HasKey(x => x.Id);
        _ = builder.Property(x => x.Id).HasColumnName("Stock_Minimo_ID").ValueGeneratedNever();
        _ = builder.Property(x => x.SucursalId).HasColumnName("Sucursal_ID");
        _ = builder.Property(x => x.ProductoId).HasColumnName("Producto_ID");
        _ = builder.Property(x => x.Minimo).HasColumnName("Minimo").HasPrecision(12, 4);

        _ = builder.HasIndex(x => new { x.TenantId, x.SucursalId, x.ProductoId }, "UX_Stock_Minimos_Sucursal_Producto")
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");
    }
}

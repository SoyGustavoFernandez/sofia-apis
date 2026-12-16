using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public class CitaServicioConfiguration : IEntityTypeConfiguration<CitaServicio>
{
    public void Configure(EntityTypeBuilder<CitaServicio> builder)
    {
        _ = builder.ToTable("Servicios_Citas");

        _ = builder.HasKey(x => x.Id);

        _ = builder.Property(x => x.Id)
            .HasColumnName("Cita_ID")
            .ValueGeneratedOnAdd();

        _ = builder.Property(x => x.PacienteId).HasColumnName("Cliente_ID");
        _ = builder.Property(x => x.ServicioId).HasColumnName("Servicio_ID");
        _ = builder.Property(x => x.SucursalId).HasColumnName("Sucursal_ID");
        _ = builder.Property(x => x.LoteId).HasColumnName("Lote_ID");
        _ = builder.Property(x => x.VentaPreviaId).HasColumnName("VentaPrevia_ID");

        // The attended sale is inserted in the same SaveChanges as the appointment, so EF must know it goes first
        _ = builder.HasOne<Venta>()
            .WithMany()
            .HasForeignKey(x => x.VentaId)
            .HasConstraintName("FK_Servicios_Citas_Venta")
            .OnDelete(DeleteBehavior.NoAction);

        // Two sales collecting the same appointment at once must not both succeed
        _ = builder.Property(x => x.RowVersion)
            .HasColumnName("RowVersion")
            .IsRowVersion();
    }
}

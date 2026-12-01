using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public sealed class LineaSolicitudTransferenciaConfiguration : IEntityTypeConfiguration<LineaSolicitudTransferencia>
{
    public void Configure(EntityTypeBuilder<LineaSolicitudTransferencia> builder)
    {
        _ = builder.ToTable("Transferencias_Solicitud_Lineas");
        _ = builder.HasKey(linea => linea.Id);
        _ = builder.Property(linea => linea.CantidadSolicitada).HasPrecision(12, 4);
        _ = builder.Property(linea => linea.CantidadAceptada).HasPrecision(12, 4);
        _ = builder.Property(linea => linea.UnidadesPorPresentacion).HasPrecision(12, 4);
        _ = builder.HasOne<Transferencia>().WithMany().HasForeignKey(linea => linea.TransferenciaId).OnDelete(DeleteBehavior.Restrict);
        _ = builder.HasOne<Medicamento>().WithMany().HasForeignKey(linea => linea.ProductoId).OnDelete(DeleteBehavior.Restrict);
        _ = builder.HasOne<PresentacionVenta>().WithMany().HasForeignKey(linea => linea.PresentacionId).OnDelete(DeleteBehavior.Restrict);
    }
}

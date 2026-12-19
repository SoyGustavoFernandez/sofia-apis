using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public class AceptacionTerminosConfiguration : IEntityTypeConfiguration<AceptacionTerminos>
{
    public void Configure(EntityTypeBuilder<AceptacionTerminos> builder)
    {
        _ = builder.ToTable("Terminos_Aceptaciones");

        _ = builder.HasKey(x => x.Id);

        _ = builder.Property(x => x.Id)
            .HasColumnName("Aceptacion_ID")
            .ValueGeneratedOnAdd();

        _ = builder.Property(x => x.CuentaId)
            .HasColumnName("Cuenta_ID");

        _ = builder.Property(x => x.Usuario)
            .HasMaxLength(AceptacionTerminos.MaxUsuarioLength)
            .IsRequired();

        _ = builder.Property(x => x.Version)
            .HasMaxLength(AceptacionTerminos.MaxVersionLength)
            .IsUnicode(false)
            .IsRequired();

        _ = builder.Property(x => x.AceptadoEn)
            .HasColumnName("Aceptado_En");

        _ = builder.Property(x => x.DireccionIp)
            .HasColumnName("Direccion_IP")
            .HasMaxLength(AceptacionTerminos.MaxDireccionIpLength)
            .IsUnicode(false);

        _ = builder.HasIndex(x => new { x.TenantId, x.Version })
            .IsUnique()
            .HasDatabaseName("UX_Terminos_Aceptaciones")
            .HasFilter(null);
    }
}

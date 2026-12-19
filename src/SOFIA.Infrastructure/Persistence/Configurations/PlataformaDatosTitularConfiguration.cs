using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public class PlataformaDatosTitularConfiguration : IEntityTypeConfiguration<PlataformaDatosTitular>
{
    public void Configure(EntityTypeBuilder<PlataformaDatosTitular> builder)
    {
        _ = builder.ToTable("Plataforma_Datos_Titular");

        _ = builder.HasKey(x => x.Id);

        _ = builder.Property(x => x.Id)
            .HasColumnName("Titular_ID")
            .ValueGeneratedOnAdd();

        _ = builder.Property(x => x.RazonSocial)
            .HasColumnName("Razon_Social")
            .HasMaxLength(PlataformaDatosTitular.MaxRazonSocialLength)
            .IsRequired();

        _ = builder.Property(x => x.Ruc)
            .HasColumnName("RUC")
            .HasMaxLength(11)
            .IsUnicode(false);

        _ = builder.Property(x => x.Domicilio)
            .HasMaxLength(PlataformaDatosTitular.MaxDomicilioLength)
            .IsRequired();

        _ = builder.Property(x => x.Correo)
            .HasMaxLength(PlataformaDatosTitular.MaxCorreoLength)
            .IsRequired();

        _ = builder.Property(x => x.Telefono)
            .HasMaxLength(15)
            .IsUnicode(false)
            .IsRequired();
    }
}

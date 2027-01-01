using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;
using SOFIA.Domain.ValueObjects;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public class EmpresaConfiguration : IEntityTypeConfiguration<Empresa>
{
    public void Configure(EntityTypeBuilder<Empresa> builder)
    {
        _ = builder.ToTable("Empresas");

        _ = builder.Property(x => x.DescuentoMaximoPorcentaje)
            .HasColumnName("Descuento_Maximo_Porcentaje")
            .HasPrecision(5, 2);

        _ = builder.HasKey(x => x.Id);

        _ = builder.Property(x => x.Id)
            .HasColumnName("Empresa_ID")
            .ValueGeneratedOnAdd();

        _ = builder.Property(x => x.Nombre)
            .HasMaxLength(200)
            .IsRequired();

        _ = builder.Property(x => x.RUC)
            .HasMaxLength(11)
            .IsFixedLength()
            .IsRequired(false)
            .HasConversion(
                r => r != null ? r.Value : null,
                v => v != null ? Ruc.From(v) : null);

        _ = builder.Property(x => x.Estado)
            .HasConversion<int>()
            .IsRequired();

        _ = builder.Property(x => x.FechaInicioTrial)
            .IsRequired();

        _ = builder.Property(x => x.FechaVencimiento)
            .IsRequired();

        _ = builder.Property(x => x.ExigirRegistroReceta)
            .HasDefaultValue(false)
            .IsRequired();

        _ = builder.Property(x => x.AnalisisRecetaIaActivadoPor)
            .HasMaxLength(Empresa.AnalisisRecetaIaActivadoPorMaxLength);

        _ = builder.Property(x => x.Plan)
            .HasConversion<int>()
            .HasDefaultValue(PlanSuscripcion.Botica)
            .HasSentinel(0)
            .IsRequired();

        _ = builder.Property(x => x.LecturasExtra)
            .HasDefaultValue(0);

        _ = builder.Ignore(x => x.AnalisisRecetaIaActivo);
        _ = builder.Ignore(x => x.EstaVigente);

        // Filtered unique index: two empresas can't share a RUC, but null is allowed (RUC not yet set)
        _ = builder.HasIndex(x => x.RUC)
            .IsUnique()
            .HasFilter("[RUC] IS NOT NULL");

        _ = builder.HasMany(x => x.Sucursales)
            .WithOne(x => x.Empresa)
            .HasForeignKey(x => x.EmpresaId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

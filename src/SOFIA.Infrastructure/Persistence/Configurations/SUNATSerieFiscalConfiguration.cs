using SOFIA.Domain.Enums;
using SOFIA.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Application.SeriesFiscales;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public sealed class SunatSerieFiscalConfiguration : IEntityTypeConfiguration<SunatSerieFiscal>
{
    public void Configure(EntityTypeBuilder<SunatSerieFiscal> builder)
    {
        _ = builder.ToTable("SUNAT_Series_Fiscales");

        _ = builder.HasKey(x => x.Id);

        _ = builder.Property(x => x.Id)
            .HasColumnName("Serie_ID")
            .ValueGeneratedOnAdd();

        _ = builder.Property(x => x.SucursalId)
            .HasColumnName("Sucursal_ID")
            .IsRequired();

        _ = builder.Property(x => x.TipoComprobante)
            .HasConversion(new EnumDescriptionConverter<TipoComprobante>())
            .HasColumnName("Tipo_Comprobante")
            .HasMaxLength(2)
            .IsRequired();

        _ = builder.Property(x => x.PrefijoSerie)
            .HasColumnName("Prefijo_Serie")
            .HasMaxLength(4)
            .IsRequired();

        _ = builder.Property(x => x.CorrelativoActual)
            .HasColumnName("Correlativo_Actual")
            .IsRequired();

        _ = builder.Property(x => x.EstadoSerie)
            .HasColumnName("Estado_Serie")
            .HasMaxLength(10)
            .IsRequired();

        // Audit properties mapping
        _ = builder.Property(x => x.CreatedAt).HasColumnName("CreatedAt");
        _ = builder.Property(x => x.CreatedBy).HasColumnName("CreatedBy");
        _ = builder.Property(x => x.LastModifiedAt).HasColumnName("LastModifiedAt");
        _ = builder.Property(x => x.LastModifiedBy).HasColumnName("LastModifiedBy");
        _ = builder.Property(x => x.IsDeleted).HasColumnName("IsDeleted");
        _ = builder.Property(x => x.DeletedAt).HasColumnName("DeletedAt");
        _ = builder.Property(x => x.DeletedBy).HasColumnName("DeletedBy");

        // Relationships
        _ = builder.HasOne(x => x.Sucursal)
            .WithMany()
            .HasForeignKey(x => x.SucursalId)
            .OnDelete(DeleteBehavior.Restrict);

        _ = builder.HasIndex(x => new { x.TenantId, x.TipoComprobante, x.PrefijoSerie })
            .HasDatabaseName(SerieFiscalIndexes.PrefijoPorTipo)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        // Credit notes need one active series per letter, every other type keeps a single one
        _ = builder.Property<string>("LetraNotaCredito")
            .HasColumnName("Letra_Nota_Credito")
            .HasMaxLength(1)
            .IsUnicode(false)
            .HasComputedColumnSql("CAST(CASE WHEN [Tipo_Comprobante] = '07' THEN LEFT([Prefijo_Serie], 1) ELSE '' END AS VARCHAR(1))", stored: true);

        // At most one active series per branch, document type and credit note letter
        _ = builder.HasIndex("SucursalId", "TipoComprobante", "LetraNotaCredito")
            .HasDatabaseName(SerieFiscalIndexes.ActivaPorSucursalTipo)
            .IsUnique()
            .HasFilter("[Estado_Serie] = 'Activa' AND [IsDeleted] = 0");

        // Soft delete query filter
    }
}

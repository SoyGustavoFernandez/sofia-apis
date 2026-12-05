using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public sealed class SunatEnvioConfiguration : IEntityTypeConfiguration<SunatEnvio>
{
    public void Configure(EntityTypeBuilder<SunatEnvio> builder)
    {
        _ = builder.ToTable("SUNAT_Envios");
        _ = builder.HasKey(x => x.Id);
        _ = builder.Property(x => x.Id).HasColumnName("Envio_ID");
        _ = builder.Property(x => x.TenantId).IsRequired();
        _ = builder.Property(x => x.ExternalId).HasMaxLength(SunatEnvio.ExternalIdMaxLength).IsRequired();
        _ = builder.Property(x => x.Ruta).HasMaxLength(SunatEnvio.RutaMaxLength).IsRequired();
        _ = builder.Property(x => x.PayloadJson).IsRequired();
        _ = builder.Property(x => x.DocumentType).HasMaxLength(SunatEnvio.DocumentTypeLength).IsUnicode(false).IsFixedLength().IsRequired();
        _ = builder.Property(x => x.Series).HasMaxLength(SunatEnvio.SeriesLength).IsUnicode(false).IsFixedLength().IsRequired();
        // Concurrency token: the worker, a manual retry and a webhook never overwrite a state they did not read
        _ = builder.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
        _ = builder.Property(x => x.ProximoIntentoUtc).HasPrecision(3);
        _ = builder.Property(x => x.UltimoCodigo).HasMaxLength(SunatEnvio.CodigoMaxLength);
        _ = builder.Property(x => x.FullNumber).HasMaxLength(SunatEnvio.FullNumberMaxLength);
        _ = builder.Property(x => x.DigestValue).HasMaxLength(SunatEnvio.DigestValueMaxLength);
        _ = builder.Property(x => x.SunatCode).HasMaxLength(SunatEnvio.SunatCodeMaxLength);
        _ = builder.Property(x => x.SunatMessage).HasMaxLength(SunatEnvio.SunatMessageMaxLength);
        _ = builder.Property(x => x.SentAtUtc).HasPrecision(3);
        _ = builder.Property(x => x.AcceptedAtUtc).HasPrecision(3);

        _ = builder.HasOne<SunatComprobanteEmitido>()
            .WithMany()
            .HasForeignKey(x => x.ComprobanteId)
            .OnDelete(DeleteBehavior.Restrict);

        // Unfiltered on purpose: a comprobante and an idempotency key are used once, deleted or not
        _ = builder.HasIndex(x => x.ComprobanteId, "UX_SUNAT_Envios_Comprobante").IsUnique();
        _ = builder.HasIndex(x => new { x.TenantId, x.ExternalId }, "UX_SUNAT_Envios_Tenant_ExternalId").IsUnique();

        // Worker queue of one company
        _ = builder.HasIndex(x => new { x.TenantId, x.Estado, x.ProximoIntentoUtc }, "IX_SUNAT_Envios_Cola");
    }
}

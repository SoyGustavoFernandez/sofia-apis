using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public sealed class SunatTenantConfigConfiguration : IEntityTypeConfiguration<SunatTenantConfig>
{
    public void Configure(EntityTypeBuilder<SunatTenantConfig> builder)
    {
        _ = builder.ToTable("SUNAT_Configuracion");
        _ = builder.HasKey(x => x.Id);
        _ = builder.Property(x => x.Id).HasColumnName("Configuracion_ID");
        _ = builder.Property(x => x.TenantId).IsRequired();
        _ = builder.Property(x => x.ApiKeyCifrada).HasMaxLength(SunatTenantConfig.SecretoMaxLength).IsRequired();
        _ = builder.Property(x => x.WebhookSecretCifrado).HasMaxLength(SunatTenantConfig.SecretoMaxLength);
        _ = builder.Property(x => x.DesdeUtc).HasPrecision(3);
        _ = builder.HasIndex(x => x.TenantId, "UX_SUNAT_Configuracion_Tenant").IsUnique();
    }
}

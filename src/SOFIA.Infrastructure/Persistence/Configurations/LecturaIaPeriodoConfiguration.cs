using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SOFIA.Domain.Entities;

namespace SOFIA.Infrastructure.Persistence.Configurations;

public class LecturaIaPeriodoConfiguration : IEntityTypeConfiguration<LecturaIaPeriodo>
{
    public void Configure(EntityTypeBuilder<LecturaIaPeriodo> builder)
    {
        _ = builder.ToTable("Empresas_Lecturas_IA");
        _ = builder.HasKey(x => new { x.EmpresaId, x.PeriodoInicio });
        _ = builder.Property(x => x.EmpresaId).HasColumnName("Empresa_ID");
        _ = builder.Property(x => x.PeriodoInicio).HasColumnName("Periodo_Inicio");
        _ = builder.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.Restrict);
    }
}

using IaBimeta.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IaBimeta.Identity.Infrastructure.Configurations;

internal sealed class StructureMappingConfiguration : IEntityTypeConfiguration<StructureMapping>
{
    public const string UniqueCodeIndex = "ix_structure_mappings_connection_kind_code";
    public const string UniqueTargetIndex = "ix_structure_mappings_connection_kind_target";

    public void Configure(EntityTypeBuilder<StructureMapping> builder)
    {
        builder.ToTable("structure_mappings");

        builder.HasKey(m => new { m.TenantId, m.Id });
        builder.Property(m => m.TenantId).HasColumnName("tenant_id").HasConversion(new TenantIdConverter()).ValueGeneratedNever();
        builder.Property(m => m.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(m => m.ConnectionId).HasColumnName("connection_id");
        builder.Property(m => m.Kind).HasColumnName("kind").HasConversion<short>();
        builder.Property(m => m.ExternalCode).HasColumnName("external_code").HasMaxLength(StructureMapping.ExternalCodeMaxLength).IsRequired();
        builder.Property(m => m.OrganizationId).HasColumnName("organization_id");
        builder.Property(m => m.BusinessUnitId).HasColumnName("business_unit_id");
        builder.Property(m => m.DepartmentId).HasColumnName("department_id");
        builder.Property(m => m.IsActive).HasColumnName("is_active");
        builder.Property(m => m.CreatedAt).HasColumnName("created_at");
        builder.Property(m => m.UpdatedAt).HasColumnName("updated_at");
        builder.Property(m => m.CreatedByUserId).HasColumnName("created_by_user_id");

        // A conexão é do mesmo esquema; a estrutura alvo (Tenancy) não tem chave estrangeira entre esquemas (DAD-2).
        builder.HasOne<IntegrationConnection>().WithMany().HasForeignKey(m => new { m.TenantId, m.ConnectionId }).OnDelete(DeleteBehavior.Cascade);

        // Sem ambiguidade na mesma conexão: um código externo aponta para UMA estrutura do tipo, e uma estrutura tem UM código por conexão e tipo. O mesmo código pode existir em conexões diferentes.
        builder.HasIndex(m => new { m.TenantId, m.ConnectionId, m.Kind, m.ExternalCode }).IsUnique().HasDatabaseName(UniqueCodeIndex);
        builder.HasIndex(m => new { m.TenantId, m.ConnectionId, m.Kind, m.OrganizationId, m.BusinessUnitId, m.DepartmentId }).IsUnique().AreNullsDistinct(false).HasDatabaseName(UniqueTargetIndex);
    }
}

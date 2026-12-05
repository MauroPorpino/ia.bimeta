using IaBimeta.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IaBimeta.Identity.Infrastructure.Configurations;

internal sealed class UserStructureLinkConfiguration : IEntityTypeConfiguration<UserStructureLink>
{
    public const string UniqueIndex = "ix_user_structure_links_unique";

    public void Configure(EntityTypeBuilder<UserStructureLink> builder)
    {
        builder.ToTable("user_structure_links");

        // TEN-3: a chave composta começa por tenant_id. O filtro global por tenant é aplicado no DbContext.
        builder.HasKey(l => new { l.TenantId, l.Id });
        builder.Property(l => l.TenantId).HasColumnName("tenant_id").HasConversion(new TenantIdConverter()).ValueGeneratedNever();
        builder.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(l => l.UserId).HasColumnName("user_id");
        builder.Property(l => l.OrganizationId).HasColumnName("organization_id");
        builder.Property(l => l.BusinessUnitId).HasColumnName("business_unit_id");
        builder.Property(l => l.DepartmentId).HasColumnName("department_id");
        builder.Property(l => l.CreatedAt).HasColumnName("created_at");
        builder.Property(l => l.CreatedByUserId).HasColumnName("created_by_user_id");

        // A referência ao usuário carrega o tenant. Organização, unidade e setor pertencem ao Tenancy (outro esquema): sem chave estrangeira entre esquemas (DAD-2).
        builder.HasOne<User>().WithMany().HasForeignKey(l => new { l.TenantId, l.UserId }).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(l => new { l.TenantId, l.UserId, l.OrganizationId, l.BusinessUnitId, l.DepartmentId }).IsUnique().AreNullsDistinct(false).HasDatabaseName(UniqueIndex);
        builder.HasIndex(l => new { l.TenantId, l.OrganizationId }).HasDatabaseName("ix_user_structure_links_tenant_id_organization_id");
    }
}

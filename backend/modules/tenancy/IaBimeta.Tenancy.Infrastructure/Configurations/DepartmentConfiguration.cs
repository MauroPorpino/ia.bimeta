using IaBimeta.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IaBimeta.Tenancy.Infrastructure.Configurations;

internal sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    /// <summary>Nome único dentro da unidade (setores COM unidade).</summary>
    public const string UniqueNameIndex = "ix_departments_tenant_id_business_unit_id_name";

    /// <summary>Nome único dentro da organização (setores SEM unidade, direto na organização).</summary>
    public const string UniqueOrganizationNameIndex = "ix_departments_tenant_id_organization_id_name_no_unit";

    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("departments");

        // TEN-3: a chave composta começa por tenant_id. O filtro global por tenant é aplicado no DbContext.
        builder.HasKey(d => new { d.TenantId, d.Id });
        builder.Property(d => d.TenantId).HasColumnName("tenant_id").HasConversion(new TenantIdConverter()).ValueGeneratedNever();
        builder.Property(d => d.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(d => d.OrganizationId).HasColumnName("organization_id");
        builder.Property(d => d.BusinessUnitId).HasColumnName("business_unit_id");
        builder.Property(d => d.Name).HasColumnName("name").HasMaxLength(Department.NameMaxLength).IsRequired();
        builder.Property(d => d.Description).HasColumnName("description").HasMaxLength(StructureRules.DescriptionMaxLength);
        builder.Property(d => d.Coverage).HasColumnName("coverage_mode").HasConversion<short>();
        builder.Property(d => d.IsActive).HasColumnName("is_active");
        builder.Property(d => d.StatusChangedAt).HasColumnName("status_changed_at");
        builder.Property(d => d.ReactivatedAt).HasColumnName("reactivated_at");
        builder.Property(d => d.CreatedAt).HasColumnName("created_at");

        // As referências carregam o tenant: o banco recusa um setor ligado à organização ou à unidade de outro tenant.
        builder.HasOne<Organization>().WithMany().HasForeignKey(d => new { d.TenantId, d.OrganizationId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BusinessUnit>().WithMany().HasForeignKey(d => new { d.TenantId, d.BusinessUnitId }).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(d => new { d.TenantId, d.BusinessUnitId, d.Name }).IsUnique().HasFilter("business_unit_id IS NOT NULL").HasDatabaseName(UniqueNameIndex);
        builder.HasIndex(d => new { d.TenantId, d.OrganizationId, d.Name }).IsUnique().HasFilter("business_unit_id IS NULL").HasDatabaseName(UniqueOrganizationNameIndex);
    }
}

internal sealed class DepartmentCoverageConfiguration : IEntityTypeConfiguration<DepartmentCoverage>
{
    public const string UniqueIndex = "ix_department_coverages_unique";

    public void Configure(EntityTypeBuilder<DepartmentCoverage> builder)
    {
        builder.ToTable("department_coverages");

        builder.HasKey(c => new { c.TenantId, c.Id });
        builder.Property(c => c.TenantId).HasColumnName("tenant_id").HasConversion(new TenantIdConverter()).ValueGeneratedNever();
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.DepartmentId).HasColumnName("department_id");
        builder.Property(c => c.OrganizationId).HasColumnName("organization_id");
        builder.Property(c => c.BusinessUnitId).HasColumnName("business_unit_id");

        builder.HasOne<Department>().WithMany().HasForeignKey(c => new { c.TenantId, c.DepartmentId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Organization>().WithMany().HasForeignKey(c => new { c.TenantId, c.OrganizationId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BusinessUnit>().WithMany().HasForeignKey(c => new { c.TenantId, c.BusinessUnitId }).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => new { c.TenantId, c.DepartmentId, c.OrganizationId, c.BusinessUnitId }).IsUnique().AreNullsDistinct(false).HasDatabaseName(UniqueIndex);
    }
}

internal sealed class DepartmentServiceEpochConfiguration : IEntityTypeConfiguration<DepartmentServiceEpoch>
{
    public const string UniqueIndex = "ix_department_service_epochs_unique";

    public void Configure(EntityTypeBuilder<DepartmentServiceEpoch> builder)
    {
        builder.ToTable("department_service_epochs");

        builder.HasKey(c => new { c.TenantId, c.Id });
        builder.Property(c => c.TenantId).HasColumnName("tenant_id").HasConversion(new TenantIdConverter()).ValueGeneratedNever();
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.DepartmentId).HasColumnName("department_id");
        builder.Property(c => c.OrganizationId).HasColumnName("organization_id");
        builder.Property(c => c.BusinessUnitId).HasColumnName("business_unit_id");
        builder.Property(c => c.ServedSince).HasColumnName("served_since");

        builder.HasOne<Department>().WithMany().HasForeignKey(c => new { c.TenantId, c.DepartmentId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Organization>().WithMany().HasForeignKey(c => new { c.TenantId, c.OrganizationId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BusinessUnit>().WithMany().HasForeignKey(c => new { c.TenantId, c.BusinessUnitId }).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => new { c.TenantId, c.DepartmentId, c.OrganizationId, c.BusinessUnitId }).IsUnique().AreNullsDistinct(false).HasDatabaseName(UniqueIndex);
    }
}

internal sealed class StructureChangeConfiguration : IEntityTypeConfiguration<StructureChange>
{
    public void Configure(EntityTypeBuilder<StructureChange> builder)
    {
        builder.ToTable("structure_changes");

        builder.HasKey(c => new { c.TenantId, c.Id });
        builder.Property(c => c.TenantId).HasColumnName("tenant_id").HasConversion(new TenantIdConverter()).ValueGeneratedNever();
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.StructureKind).HasColumnName("structure_kind").HasConversion<short>();
        builder.Property(c => c.StructureId).HasColumnName("structure_id");
        builder.Property(c => c.Action).HasColumnName("action").HasMaxLength(60).IsRequired();
        builder.Property(c => c.Previous).HasColumnName("previous").HasMaxLength(StructureChange.DetailMaxLength);
        builder.Property(c => c.Next).HasColumnName("next").HasMaxLength(StructureChange.DetailMaxLength);
        builder.Property(c => c.Reason).HasColumnName("reason").HasMaxLength(StructureChange.DetailMaxLength);
        builder.Property(c => c.ActorUserId).HasColumnName("actor_user_id");
        builder.Property(c => c.OccurredAt).HasColumnName("occurred_at");

        builder.HasIndex(c => new { c.TenantId, c.StructureKind, c.StructureId, c.OccurredAt }).HasDatabaseName("ix_structure_changes_structure");
    }
}

using IaBimeta.Identity.Domain.Licensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IaBimeta.Identity.Infrastructure.Configurations;

// Subdomínio comercial (Licensing) do Identity, Etapa 07.2A. Precisão explícita em toda coluna monetária (DE-E07-H02, H20): preço unitário numeric(14,2); valores numeric(18,2); percentual numeric(7,4). As garantias que a aplicação
// sozinha não dá (imutabilidade integral das versões publicadas, não sobreposição de condições, histórico somente acréscimo, estados só 1 e 9) estão em CHECKs e gatilhos criados pelas migrations Licensing01 e Licensing02.

internal sealed class PriceTableConfiguration : IEntityTypeConfiguration<PriceTable>
{
    public const string UniqueNameIndex = "ux_license_price_tables_name";
    public const string UniqueDefaultIndex = "ux_license_price_tables_default";

    public void Configure(EntityTypeBuilder<PriceTable> builder)
    {
        builder.ToTable("license_price_tables", t =>
        {
            t.HasCheckConstraint("ck_license_price_tables_status", "status IN (1, 2)");
            t.HasCheckConstraint("ck_license_price_tables_default_active", "NOT is_default OR status = 1");
            t.HasCheckConstraint("ck_license_price_tables_currency", "currency_code ~ '^[A-Z]{3}$'");
        });
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(t => t.Name).HasColumnName("name").HasMaxLength(PriceTable.NameMaxLength).IsRequired();
        builder.Property(t => t.Description).HasColumnName("description").HasMaxLength(PriceTable.DescriptionMaxLength);
        builder.Property(t => t.CurrencyCode).HasColumnName("currency_code").HasColumnType("character(3)").IsRequired();
        builder.Property(t => t.IsDefault).HasColumnName("is_default");
        builder.Property(t => t.Status).HasColumnName("status").HasConversion<int>();
        builder.Property(t => t.CreatedAt).HasColumnName("created_at");
        builder.Property(t => t.CreatedByUserId).HasColumnName("created_by_user_id");
        builder.Property(t => t.UpdatedAt).HasColumnName("updated_at");
        builder.Property(t => t.UpdatedByUserId).HasColumnName("updated_by_user_id");
        builder.Property(t => t.Revision).HasColumnName("revision").IsConcurrencyToken();

        builder.HasIndex(t => t.IsDefault).IsUnique().HasFilter("is_default").HasDatabaseName(UniqueDefaultIndex);
    }
}

internal sealed class PriceTableVersionConfiguration : IEntityTypeConfiguration<PriceTableVersion>
{
    public const string UniqueNumberIndex = "ux_license_price_table_versions_number";
    public const string UniquePublishedDateIndex = "ux_license_price_table_versions_published_date";

    public void Configure(EntityTypeBuilder<PriceTableVersion> builder)
    {
        builder.ToTable("license_price_table_versions", t =>
        {
            t.HasCheckConstraint("ck_license_price_table_versions_status", "status IN (1, 2)");
            t.HasCheckConstraint("ck_license_price_table_versions_hash", "status = 1 OR composition_hash IS NOT NULL");
            t.HasCheckConstraint("ck_license_price_table_versions_minimum", "minimum_quantity BETWEEN 1 AND 100000");
        });
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(v => v.TableId).HasColumnName("table_id");
        builder.Property(v => v.VersionNumber).HasColumnName("version_number");
        builder.Property(v => v.Status).HasColumnName("status").HasConversion<int>();
        builder.Property(v => v.EffectiveFrom).HasColumnName("effective_from").HasColumnType("date");
        builder.Property(v => v.MinimumQuantity).HasColumnName("minimum_quantity");
        builder.Property(v => v.CompositionHash).HasColumnName("composition_hash").HasMaxLength(64);
        builder.Property(v => v.PublishedAt).HasColumnName("published_at");
        builder.Property(v => v.PublishedByUserId).HasColumnName("published_by_user_id");
        builder.Property(v => v.CreatedAt).HasColumnName("created_at");
        builder.Property(v => v.CreatedByUserId).HasColumnName("created_by_user_id");
        builder.Property(v => v.UpdatedAt).HasColumnName("updated_at");
        builder.Property(v => v.UpdatedByUserId).HasColumnName("updated_by_user_id");
        builder.Property(v => v.Revision).HasColumnName("revision").IsConcurrencyToken();

        builder.HasOne<PriceTable>().WithMany().HasForeignKey(v => v.TableId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(v => new { v.TableId, v.VersionNumber }).IsUnique().HasDatabaseName(UniqueNumberIndex);
        builder.HasIndex(v => new { v.TableId, v.EffectiveFrom }).IsUnique().HasFilter("status = 2").HasDatabaseName(UniquePublishedDateIndex);
    }
}

internal sealed class PriceBandRowConfiguration : IEntityTypeConfiguration<PriceBandRow>
{
    public void Configure(EntityTypeBuilder<PriceBandRow> builder)
    {
        builder.ToTable("license_price_bands", t =>
        {
            t.HasCheckConstraint("ck_license_price_bands_from", "from_quantity >= 1 AND from_quantity <= 100000");
            t.HasCheckConstraint("ck_license_price_bands_to", "to_quantity IS NULL OR (to_quantity >= from_quantity AND to_quantity <= 100000)");
            t.HasCheckConstraint("ck_license_price_bands_price", "unit_price >= 0.01 AND unit_price <= 99999999.99");
        });
        builder.HasKey(b => new { b.VersionId, b.Ordinal });
        builder.Property(b => b.VersionId).HasColumnName("version_id");
        builder.Property(b => b.Ordinal).HasColumnName("ordinal");
        builder.Property(b => b.FromQuantity).HasColumnName("from_quantity");
        builder.Property(b => b.ToQuantity).HasColumnName("to_quantity");
        builder.Property(b => b.UnitPrice).HasColumnName("unit_price").HasPrecision(14, 2);
        builder.HasOne<PriceTableVersion>().WithMany().HasForeignKey(b => b.VersionId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LicenseContractConfiguration : IEntityTypeConfiguration<LicenseContract>
{
    public const string UniqueOpenIndex = "ux_license_contracts_open_per_tenant";

    public void Configure(EntityTypeBuilder<LicenseContract> builder)
    {
        builder.ToTable("license_contracts", t =>
        {
            // DE-E07-H01/H03: na 07.2A só "Em preparação" (1) e "Descartado" (9). Outros estados exigem migration aprovada da 07.2B.
            t.HasCheckConstraint("ck_license_contracts_status", "status IN (1, 9)");
            t.HasCheckConstraint("ck_license_contracts_quantity", "licensed_quantity BETWEEN 1 AND 100000");
            t.HasCheckConstraint("ck_license_contracts_dates", "planned_end_date IS NULL OR planned_end_date >= planned_start_date");
            t.HasCheckConstraint("ck_license_contracts_currency", "currency_code ~ '^[A-Z]{3}$'");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.CustomerTenantId).HasColumnName("tenant_id");
        builder.Property(c => c.Status).HasColumnName("status").HasConversion<int>();
        builder.Property(c => c.CurrencyCode).HasColumnName("currency_code").HasColumnType("character(3)").IsRequired();
        builder.Property(c => c.PriceTableId).HasColumnName("price_table_id");
        builder.Property(c => c.PriceTableVersionId).HasColumnName("price_table_version_id");
        builder.Property(c => c.LicensedQuantity).HasColumnName("licensed_quantity");
        builder.Property(c => c.PlannedStartDate).HasColumnName("planned_start_date").HasColumnType("date");
        builder.Property(c => c.PlannedEndDate).HasColumnName("planned_end_date").HasColumnType("date");
        builder.Property(c => c.CreatedAt).HasColumnName("created_at");
        builder.Property(c => c.CreatedByUserId).HasColumnName("created_by_user_id");
        builder.Property(c => c.UpdatedAt).HasColumnName("updated_at");
        builder.Property(c => c.UpdatedByUserId).HasColumnName("updated_by_user_id");
        builder.Property(c => c.DiscardedAt).HasColumnName("discarded_at");
        builder.Property(c => c.DiscardedByUserId).HasColumnName("discarded_by_user_id");
        builder.Property(c => c.Revision).HasColumnName("revision").IsConcurrencyToken();

        builder.HasOne<PriceTable>().WithMany().HasForeignKey(c => c.PriceTableId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PriceTableVersion>().WithMany().HasForeignKey(c => c.PriceTableVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => c.CustomerTenantId).IsUnique().HasFilter("status = 1").HasDatabaseName(UniqueOpenIndex);
    }
}

internal sealed class SpecialConditionConfiguration : IEntityTypeConfiguration<SpecialCondition>
{
    public void Configure(EntityTypeBuilder<SpecialCondition> builder)
    {
        builder.ToTable("license_special_conditions", t =>
        {
            t.HasCheckConstraint("ck_license_special_conditions_status", "status IN (1, 2)");
            t.HasCheckConstraint("ck_license_special_conditions_kind",
                "(kind = 1 AND percent IS NOT NULL AND amount IS NULL AND percent > 0 AND percent <= 100) OR " +
                "(kind = 2 AND percent IS NULL AND amount IS NOT NULL AND amount > 0) OR " +
                "(kind = 3 AND percent IS NULL AND amount IS NOT NULL AND amount >= 0)");
            // DE-E07-H10: início e encerramento no dia 1 de um mês; intervalo semiaberto [valid_from, valid_until).
            t.HasCheckConstraint("ck_license_special_conditions_from_day1", "EXTRACT(DAY FROM valid_from) = 1");
            t.HasCheckConstraint("ck_license_special_conditions_until_day1", "valid_until IS NULL OR EXTRACT(DAY FROM valid_until) = 1");
            t.HasCheckConstraint("ck_license_special_conditions_range", "valid_until IS NULL OR valid_until > valid_from");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.ContractId).HasColumnName("contract_id");
        builder.Property(c => c.CustomerTenantId).HasColumnName("tenant_id");
        builder.Property(c => c.Kind).HasColumnName("kind").HasConversion<int>();
        builder.Property(c => c.Percent).HasColumnName("percent").HasPrecision(7, 4);
        builder.Property(c => c.Amount).HasColumnName("amount").HasPrecision(18, 2);
        builder.Property(c => c.ValidFrom).HasColumnName("valid_from").HasColumnType("date");
        builder.Property(c => c.ValidUntil).HasColumnName("valid_until").HasColumnType("date");
        builder.Property(c => c.Status).HasColumnName("status").HasConversion<int>();
        builder.Property(c => c.CreatedAt).HasColumnName("created_at");
        builder.Property(c => c.CreatedByUserId).HasColumnName("created_by_user_id");
        builder.Property(c => c.RecordedOn).HasColumnName("recorded_on").HasColumnType("date");
        builder.Property(c => c.EndScheduledAt).HasColumnName("end_scheduled_at");
        builder.Property(c => c.EndScheduledByUserId).HasColumnName("end_scheduled_by_user_id");
        builder.Property(c => c.EndScheduledOn).HasColumnName("end_scheduled_on").HasColumnType("date");
        builder.Property(c => c.CancelledAt).HasColumnName("cancelled_at");
        builder.Property(c => c.CancelledByUserId).HasColumnName("cancelled_by_user_id");
        builder.Property(c => c.CancelledOn).HasColumnName("cancelled_on").HasColumnType("date");
        builder.Property(c => c.Revision).HasColumnName("revision").IsConcurrencyToken();
        builder.Ignore(c => c.Terms);

        builder.HasOne<LicenseContract>().WithMany().HasForeignKey(c => c.ContractId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.ContractId, c.ValidFrom }).HasDatabaseName("ix_license_special_conditions_contract_from");
    }
}

internal sealed class ContractHistoryEntryConfiguration : IEntityTypeConfiguration<ContractHistoryEntry>
{
    public const string UniqueSequenceIndex = "ux_license_contract_history_sequence";

    public void Configure(EntityTypeBuilder<ContractHistoryEntry> builder)
    {
        builder.ToTable("license_contract_history");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(h => h.ContractId).HasColumnName("contract_id");
        builder.Property(h => h.CustomerTenantId).HasColumnName("tenant_id");
        builder.Property(h => h.Sequence).HasColumnName("sequence");
        builder.Property(h => h.Kind).HasColumnName("kind").HasMaxLength(60).IsRequired();
        builder.Property(h => h.RecordedOn).HasColumnName("recorded_on").HasColumnType("date");
        builder.Property(h => h.CommercialTimeZone).HasColumnName("commercial_time_zone").HasMaxLength(64).IsRequired();
        builder.Property(h => h.CalculationRuleVersion).HasColumnName("calculation_rule_version").HasMaxLength(40).IsRequired();
        builder.Property(h => h.CompositionHash).HasColumnName("composition_hash").HasMaxLength(64);
        builder.Property(h => h.Snapshot).HasColumnName("snapshot").HasColumnType("jsonb").IsRequired();
        builder.Property(h => h.ActorUserId).HasColumnName("actor_user_id");
        builder.Property(h => h.ReasonCode).HasColumnName("reason_code").HasMaxLength(60);
        builder.Property(h => h.OccurredAt).HasColumnName("occurred_at");

        builder.HasOne<LicenseContract>().WithMany().HasForeignKey(h => h.ContractId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(h => new { h.ContractId, h.Sequence }).IsUnique().HasDatabaseName(UniqueSequenceIndex);
    }
}

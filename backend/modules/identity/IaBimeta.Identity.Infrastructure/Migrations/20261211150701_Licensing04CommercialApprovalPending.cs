using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IaBimeta.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Licensing04CommercialApprovalPending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // R2 (Prompt 09, DE-E07-H22): a aprovação comercial pendente passa a ser uma MARCA EXPLÍCITA, separada do autor da linha. Assim uma restrição individual legítima (com autor) coexiste com a pendência,
            // e retirá-la nunca torna a permissão efetiva sem aprovação expressa. Aditiva; nenhuma linha comercial é inserida e nenhuma permissão muda de efeito.
            migrationBuilder.AddColumn<bool>(
                name: "commercial_approval_pending",
                schema: "identity",
                table: "user_permission_overrides",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // As restrições criadas pela Licensing03 (Deny comercial, escopo do tenant, sem autor) são as pendências existentes.
            migrationBuilder.Sql(CommercialAccessTransitionSql.MarkPending());

            // Uma linha pendente é sempre uma RESTRIÇÃO comercial do escopo do tenant: a permissão nunca fica efetiva enquanto pende.
            migrationBuilder.Sql("""
                ALTER TABLE identity.user_permission_overrides ADD CONSTRAINT ck_user_permission_overrides_commercial_pending
                CHECK (NOT commercial_approval_pending OR (effect = 'Deny' AND organization_id IS NULL
                    AND permission IN ('PlatformCommercialRead', 'PlatformPriceTableManage', 'PlatformContractManage', 'PlatformDiscountManage', 'PlatformCommercialAuditRead')));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Sem reversão automática: sem a marca, uma restrição individual sobre permissão pendente deixaria de ser distinguível e retirá-la concederia acesso comercial sem aprovação expressa (DE-E07-H22).
            throw new NotSupportedException("A marca de aprovação comercial pendente não é revertida automaticamente (DE-E07-H22).");
        }
    }
}

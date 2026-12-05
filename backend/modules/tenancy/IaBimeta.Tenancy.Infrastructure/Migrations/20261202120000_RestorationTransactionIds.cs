using IaBimeta.Tenancy.Infrastructure;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IaBimeta.Tenancy.Infrastructure.Migrations
{
    /// <summary>
    /// R8-01 (oitava auditoria, 02/12/2026). ADITIVA: guarda, com cada restauração de estrutura, o identificador da TRANSAÇÃO que a aplicou (<c>pg_current_xact_id()</c>), para que se possa provar, sem relógio, se a restauração estava confirmada
    /// no instante em que uma mensagem foi recebida (snapshot transacional do Receiver, <c>pg_visible_in_snapshot</c>). As colunas não entram no modelo do EF (são lidas por consulta própria); um gatilho as preenche por construção, então qualquer
    /// caminho que mude <c>reactivated_at</c> (ou insira uma época de atendimento) carimba a transação, inclusive um UPDATE direto. Linhas anteriores ficam com NULL (o julgamento usa o instante, como antes). O <c>Down</c> remove só o que o
    /// <c>Up</c> criou.
    /// </summary>
    [DbContext(typeof(TenancyDbContext))]
    [Migration("20261202120000_RestorationTransactionIds")]
    public partial class RestorationTransactionIds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE tenancy.organizations ADD COLUMN IF NOT EXISTS reactivated_txid bigint NULL;");
            migrationBuilder.Sql("ALTER TABLE tenancy.business_units ADD COLUMN IF NOT EXISTS reactivated_txid bigint NULL;");
            migrationBuilder.Sql("ALTER TABLE tenancy.departments ADD COLUMN IF NOT EXISTS reactivated_txid bigint NULL;");
            migrationBuilder.Sql("ALTER TABLE tenancy.department_service_epochs ADD COLUMN IF NOT EXISTS served_since_txid bigint NULL;");

            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION tenancy.stamp_reactivation_txid() RETURNS trigger AS $$
BEGIN
    IF NEW.reactivated_at IS DISTINCT FROM OLD.reactivated_at THEN
        NEW.reactivated_txid := pg_current_xact_id()::text::bigint;
    END IF;
    RETURN NEW;
END
$$ LANGUAGE plpgsql;");

            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION tenancy.stamp_served_since_txid() RETURNS trigger AS $$
BEGIN
    IF NEW.served_since_txid IS NULL THEN
        NEW.served_since_txid := pg_current_xact_id()::text::bigint;
    END IF;
    RETURN NEW;
END
$$ LANGUAGE plpgsql;");

            migrationBuilder.Sql("CREATE TRIGGER trg_organizations_reactivation_txid BEFORE UPDATE ON tenancy.organizations FOR EACH ROW EXECUTE FUNCTION tenancy.stamp_reactivation_txid();");
            migrationBuilder.Sql("CREATE TRIGGER trg_business_units_reactivation_txid BEFORE UPDATE ON tenancy.business_units FOR EACH ROW EXECUTE FUNCTION tenancy.stamp_reactivation_txid();");
            migrationBuilder.Sql("CREATE TRIGGER trg_departments_reactivation_txid BEFORE UPDATE ON tenancy.departments FOR EACH ROW EXECUTE FUNCTION tenancy.stamp_reactivation_txid();");
            migrationBuilder.Sql("CREATE TRIGGER trg_department_service_epochs_txid BEFORE INSERT ON tenancy.department_service_epochs FOR EACH ROW EXECUTE FUNCTION tenancy.stamp_served_since_txid();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_department_service_epochs_txid ON tenancy.department_service_epochs;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_departments_reactivation_txid ON tenancy.departments;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_business_units_reactivation_txid ON tenancy.business_units;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_organizations_reactivation_txid ON tenancy.organizations;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS tenancy.stamp_served_since_txid();");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS tenancy.stamp_reactivation_txid();");
            migrationBuilder.Sql("ALTER TABLE tenancy.department_service_epochs DROP COLUMN IF EXISTS served_since_txid;");
            migrationBuilder.Sql("ALTER TABLE tenancy.departments DROP COLUMN IF EXISTS reactivated_txid;");
            migrationBuilder.Sql("ALTER TABLE tenancy.business_units DROP COLUMN IF EXISTS reactivated_txid;");
            migrationBuilder.Sql("ALTER TABLE tenancy.organizations DROP COLUMN IF EXISTS reactivated_txid;");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IaBimeta.Tenancy.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StructureHierarchy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_departments_tenant_id_business_unit_id_name",
                schema: "tenancy",
                table: "departments");

            migrationBuilder.AddColumn<string>(
                name: "address",
                schema: "tenancy",
                table: "organizations",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "country",
                schema: "tenancy",
                table: "organizations",
                type: "character varying(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "BR");

            migrationBuilder.AddColumn<string>(
                name: "email",
                schema: "tenancy",
                table: "organizations",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                schema: "tenancy",
                table: "organizations",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "legal_name",
                schema: "tenancy",
                table: "organizations",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "phone",
                schema: "tenancy",
                table: "organizations",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reactivated_at",
                schema: "tenancy",
                table: "organizations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "status_changed_at",
                schema: "tenancy",
                table: "organizations",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "tax_id",
                schema: "tenancy",
                table: "organizations",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "time_zone",
                schema: "tenancy",
                table: "organizations",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "America/Sao_Paulo");

            migrationBuilder.AddColumn<string>(
                name: "trade_name",
                schema: "tenancy",
                table: "organizations",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "business_unit_id",
                schema: "tenancy",
                table: "departments",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<short>(
                name: "coverage_mode",
                schema: "tenancy",
                table: "departments",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.AddColumn<string>(
                name: "description",
                schema: "tenancy",
                table: "departments",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                schema: "tenancy",
                table: "departments",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            // A organização do setor existente é a da unidade dele (preenchida abaixo, antes de a coluna virar obrigatória). Nenhum registro histórico recebe unidade ou setor arbitrários.
            migrationBuilder.AddColumn<Guid>(
                name: "organization_id",
                schema: "tenancy",
                table: "departments",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE tenancy.departments d SET organization_id = u.organization_id FROM tenancy.business_units u WHERE u.tenant_id = d.tenant_id AND u.id = d.business_unit_id;");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reactivated_at",
                schema: "tenancy",
                table: "departments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "status_changed_at",
                schema: "tenancy",
                table: "departments",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "address",
                schema: "tenancy",
                table: "business_units",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "email",
                schema: "tenancy",
                table: "business_units",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                schema: "tenancy",
                table: "business_units",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "phone",
                schema: "tenancy",
                table: "business_units",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reactivated_at",
                schema: "tenancy",
                table: "business_units",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "status_changed_at",
                schema: "tenancy",
                table: "business_units",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "tax_id",
                schema: "tenancy",
                table: "business_units",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "time_zone",
                schema: "tenancy",
                table: "business_units",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "department_coverages",
                schema: "tenancy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_unit_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_department_coverages", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_department_coverages_business_units_tenant_id_business_unit~",
                        columns: x => new { x.tenant_id, x.business_unit_id },
                        principalSchema: "tenancy",
                        principalTable: "business_units",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_department_coverages_departments_tenant_id_department_id",
                        columns: x => new { x.tenant_id, x.department_id },
                        principalSchema: "tenancy",
                        principalTable: "departments",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_department_coverages_organizations_tenant_id_organization_id",
                        columns: x => new { x.tenant_id, x.organization_id },
                        principalSchema: "tenancy",
                        principalTable: "organizations",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "structure_changes",
                schema: "tenancy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    structure_kind = table.Column<short>(type: "smallint", nullable: false),
                    structure_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    previous = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: true),
                    next = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: true),
                    reason = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: true),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_structure_changes", x => new { x.tenant_id, x.id });
                });

            // A situação cadastral anterior ao registro é "ativa desde a criação"; o corte de reativação continua nulo (nunca foi reativada).
            migrationBuilder.Sql("UPDATE tenancy.organizations SET status_changed_at = created_at;");
            migrationBuilder.Sql("UPDATE tenancy.business_units SET status_changed_at = created_at;");
            migrationBuilder.Sql("UPDATE tenancy.departments SET status_changed_at = created_at;");

            migrationBuilder.AlterColumn<Guid>(
                name: "organization_id",
                schema: "tenancy",
                table: "departments",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_departments_tenant_id_business_unit_id_name",
                schema: "tenancy",
                table: "departments",
                columns: new[] { "tenant_id", "business_unit_id", "name" },
                unique: true,
                filter: "business_unit_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_departments_tenant_id_organization_id_name_no_unit",
                schema: "tenancy",
                table: "departments",
                columns: new[] { "tenant_id", "organization_id", "name" },
                unique: true,
                filter: "business_unit_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_department_coverages_tenant_id_business_unit_id",
                schema: "tenancy",
                table: "department_coverages",
                columns: new[] { "tenant_id", "business_unit_id" });

            migrationBuilder.CreateIndex(
                name: "IX_department_coverages_tenant_id_organization_id",
                schema: "tenancy",
                table: "department_coverages",
                columns: new[] { "tenant_id", "organization_id" });

            migrationBuilder.CreateIndex(
                name: "ix_department_coverages_unique",
                schema: "tenancy",
                table: "department_coverages",
                columns: new[] { "tenant_id", "department_id", "organization_id", "business_unit_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_structure_changes_structure",
                schema: "tenancy",
                table: "structure_changes",
                columns: new[] { "tenant_id", "structure_kind", "structure_id", "occurred_at" });

            migrationBuilder.AddForeignKey(
                name: "FK_departments_organizations_tenant_id_organization_id",
                schema: "tenancy",
                table: "departments",
                columns: new[] { "tenant_id", "organization_id" },
                principalSchema: "tenancy",
                principalTable: "organizations",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_departments_organizations_tenant_id_organization_id",
                schema: "tenancy",
                table: "departments");

            migrationBuilder.DropTable(
                name: "department_coverages",
                schema: "tenancy");

            migrationBuilder.DropTable(
                name: "structure_changes",
                schema: "tenancy");

            migrationBuilder.DropIndex(
                name: "ix_departments_tenant_id_business_unit_id_name",
                schema: "tenancy",
                table: "departments");

            migrationBuilder.DropIndex(
                name: "ix_departments_tenant_id_organization_id_name_no_unit",
                schema: "tenancy",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "address",
                schema: "tenancy",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "country",
                schema: "tenancy",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "email",
                schema: "tenancy",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "is_active",
                schema: "tenancy",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "legal_name",
                schema: "tenancy",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "phone",
                schema: "tenancy",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "reactivated_at",
                schema: "tenancy",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "status_changed_at",
                schema: "tenancy",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "tax_id",
                schema: "tenancy",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "time_zone",
                schema: "tenancy",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "trade_name",
                schema: "tenancy",
                table: "organizations");

            migrationBuilder.DropColumn(
                name: "coverage_mode",
                schema: "tenancy",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "description",
                schema: "tenancy",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "is_active",
                schema: "tenancy",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "organization_id",
                schema: "tenancy",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "reactivated_at",
                schema: "tenancy",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "status_changed_at",
                schema: "tenancy",
                table: "departments");

            migrationBuilder.DropColumn(
                name: "address",
                schema: "tenancy",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "email",
                schema: "tenancy",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "is_active",
                schema: "tenancy",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "phone",
                schema: "tenancy",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "reactivated_at",
                schema: "tenancy",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "status_changed_at",
                schema: "tenancy",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "tax_id",
                schema: "tenancy",
                table: "business_units");

            migrationBuilder.DropColumn(
                name: "time_zone",
                schema: "tenancy",
                table: "business_units");

            migrationBuilder.AlterColumn<Guid>(
                name: "business_unit_id",
                schema: "tenancy",
                table: "departments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_departments_tenant_id_business_unit_id_name",
                schema: "tenancy",
                table: "departments",
                columns: new[] { "tenant_id", "business_unit_id", "name" },
                unique: true);
        }
    }
}

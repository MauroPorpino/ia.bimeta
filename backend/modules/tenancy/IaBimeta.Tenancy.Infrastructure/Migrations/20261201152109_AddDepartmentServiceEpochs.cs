using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IaBimeta.Tenancy.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDepartmentServiceEpochs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "department_service_epochs",
                schema: "tenancy",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    department_id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                    business_unit_id = table.Column<Guid>(type: "uuid", nullable: true),
                    served_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_department_service_epochs", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_department_service_epochs_business_units_tenant_id_business~",
                        columns: x => new { x.tenant_id, x.business_unit_id },
                        principalSchema: "tenancy",
                        principalTable: "business_units",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_department_service_epochs_departments_tenant_id_department_~",
                        columns: x => new { x.tenant_id, x.department_id },
                        principalSchema: "tenancy",
                        principalTable: "departments",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_department_service_epochs_organizations_tenant_id_organizat~",
                        columns: x => new { x.tenant_id, x.organization_id },
                        principalSchema: "tenancy",
                        principalTable: "organizations",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_department_service_epochs_tenant_id_business_unit_id",
                schema: "tenancy",
                table: "department_service_epochs",
                columns: new[] { "tenant_id", "business_unit_id" });

            migrationBuilder.CreateIndex(
                name: "IX_department_service_epochs_tenant_id_organization_id",
                schema: "tenancy",
                table: "department_service_epochs",
                columns: new[] { "tenant_id", "organization_id" });

            migrationBuilder.CreateIndex(
                name: "ix_department_service_epochs_unique",
                schema: "tenancy",
                table: "department_service_epochs",
                columns: new[] { "tenant_id", "department_id", "organization_id", "business_unit_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "department_service_epochs",
                schema: "tenancy");
        }
    }
}

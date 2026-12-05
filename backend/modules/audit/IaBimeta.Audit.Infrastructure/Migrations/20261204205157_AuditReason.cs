using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IaBimeta.Audit.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AuditReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "reason",
                schema: "audit",
                table: "audit_events",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "reason",
                schema: "audit",
                table: "audit_events");
        }
    }
}

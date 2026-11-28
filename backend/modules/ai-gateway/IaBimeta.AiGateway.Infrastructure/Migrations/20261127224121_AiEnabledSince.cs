using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IaBimeta.AiGateway.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AiEnabledSince : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ai_enabled_since",
                schema: "ai_gateway",
                table: "ai_tenant_settings",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ai_enabled_since",
                schema: "ai_gateway",
                table: "ai_tenant_settings");
        }
    }
}

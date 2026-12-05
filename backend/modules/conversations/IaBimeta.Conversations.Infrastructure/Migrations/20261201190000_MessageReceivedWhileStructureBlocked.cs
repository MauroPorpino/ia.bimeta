using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IaBimeta.Conversations.Infrastructure.Migrations
{
    /// <summary>
    /// R5-03 (quinta auditoria): marca de ADMISSÃO da mensagem do cliente registrada com o contexto estrutural bloqueado. ADITIVA (coluna booleana com padrão falso: linhas existentes ficam como estão, nenhum dado é alterado ou
    /// removido). O Down remove só a coluna nova.
    /// </summary>
    [DbContext(typeof(ConversationsDbContext))]
    [Migration("20261201190000_MessageReceivedWhileStructureBlocked")]
    public partial class MessageReceivedWhileStructureBlocked : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "received_while_structure_blocked",
                schema: "conversations",
                table: "messages",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "received_while_structure_blocked",
                schema: "conversations",
                table: "messages");
        }
    }
}
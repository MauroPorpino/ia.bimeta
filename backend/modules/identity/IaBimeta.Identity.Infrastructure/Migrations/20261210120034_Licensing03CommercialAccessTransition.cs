using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IaBimeta.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Licensing03CommercialAccessTransition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // DE-E07-H22: os operadores EXISTENTES recebem restrição individual das cinco permissões comerciais (aprovação expressa e rastreável depois, pelo comando commercial-access). Nenhuma linha comercial é inserida.
            migrationBuilder.Sql(CommercialAccessTransitionSql.Build());
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Sem reversão automática: remover as restrições concederia acesso comercial sem aprovação expressa (DE-E07-H22).
            throw new NotSupportedException("A transição das permissões comerciais não é revertida automaticamente: a aprovação é por operador (commercial-access approve).");
        }
    }
}

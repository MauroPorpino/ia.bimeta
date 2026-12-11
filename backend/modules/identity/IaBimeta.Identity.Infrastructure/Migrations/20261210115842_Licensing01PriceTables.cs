using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IaBimeta.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Licensing01PriceTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "license_price_tables",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    currency_code = table.Column<string>(type: "character(3)", nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_license_price_tables", x => x.id);
                    table.CheckConstraint("ck_license_price_tables_currency", "currency_code ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_license_price_tables_default_active", "NOT is_default OR status = 1");
                    table.CheckConstraint("ck_license_price_tables_status", "status IN (1, 2)");
                });

            migrationBuilder.CreateTable(
                name: "license_price_table_versions",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    table_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_number = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    minimum_quantity = table.Column<int>(type: "integer", nullable: false),
                    composition_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_license_price_table_versions", x => x.id);
                    table.CheckConstraint("ck_license_price_table_versions_hash", "status = 1 OR composition_hash IS NOT NULL");
                    table.CheckConstraint("ck_license_price_table_versions_minimum", "minimum_quantity BETWEEN 1 AND 100000");
                    table.CheckConstraint("ck_license_price_table_versions_status", "status IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_license_price_table_versions_license_price_tables_table_id",
                        column: x => x.table_id,
                        principalSchema: "identity",
                        principalTable: "license_price_tables",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "license_price_bands",
                schema: "identity",
                columns: table => new
                {
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ordinal = table.Column<int>(type: "integer", nullable: false),
                    from_quantity = table.Column<int>(type: "integer", nullable: false),
                    to_quantity = table.Column<int>(type: "integer", nullable: true),
                    unit_price = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_license_price_bands", x => new { x.version_id, x.ordinal });
                    table.CheckConstraint("ck_license_price_bands_from", "from_quantity >= 1 AND from_quantity <= 100000");
                    table.CheckConstraint("ck_license_price_bands_price", "unit_price >= 0.01 AND unit_price <= 99999999.99");
                    table.CheckConstraint("ck_license_price_bands_to", "to_quantity IS NULL OR (to_quantity >= from_quantity AND to_quantity <= 100000)");
                    table.ForeignKey(
                        name: "FK_license_price_bands_license_price_table_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "identity",
                        principalTable: "license_price_table_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_license_price_table_versions_number",
                schema: "identity",
                table: "license_price_table_versions",
                columns: new[] { "table_id", "version_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_license_price_table_versions_published_date",
                schema: "identity",
                table: "license_price_table_versions",
                columns: new[] { "table_id", "effective_from" },
                unique: true,
                filter: "status = 2");

            migrationBuilder.CreateIndex(
                name: "ux_license_price_tables_default",
                schema: "identity",
                table: "license_price_tables",
                column: "is_default",
                unique: true,
                filter: "is_default");

            // Etapa 07.2A (B1, DE-E07-H14): garantias que a aplicação sozinha não dá. Nome único sem distinção de maiúsculas; moeda imutável; versão PUBLICADA integralmente imutável (versão e faixas: inclusão, alteração,
            // movimentação, exclusão e TRUNCATE recusados pelo banco). O gatilho de faixa lê a versão-mãe FOR SHARE: espera o FOR UPDATE de uma publicação concorrente e, depois do commit dela, vê a versão publicada e recusa
            // (READ COMMITTED) ou falha por serialização (REPEATABLE READ/SERIALIZABLE). Limite declarado: quem tem privilégio de dono do banco pode desativar gatilhos (gestão de acesso ao banco).
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_license_price_tables_name ON identity.license_price_tables (lower(name));

                CREATE FUNCTION identity.license_refuse_truncate() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    RAISE EXCEPTION '%: TRUNCATE não é permitido nas tabelas comerciais', TG_ARGV[0] USING ERRCODE = 'P0001';
                END
                $fn$;

                CREATE FUNCTION identity.license_price_tables_guard() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF NEW.currency_code IS DISTINCT FROM OLD.currency_code THEN
                        RAISE EXCEPTION 'commercial.currency-mismatch: a moeda da tabela comercial é imutável' USING ERRCODE = 'P0001';
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                CREATE TRIGGER trg_license_price_tables_guard BEFORE UPDATE ON identity.license_price_tables
                    FOR EACH ROW EXECUTE FUNCTION identity.license_price_tables_guard();

                CREATE FUNCTION identity.license_price_versions_guard() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        IF NEW.status <> 1 THEN
                            RAISE EXCEPTION 'commercial.version-immutable: toda versão nasce rascunho e só é publicada pela aplicação' USING ERRCODE = 'P0001';
                        END IF;
                        RETURN NEW;
                    END IF;
                    IF OLD.status = 2 THEN
                        RAISE EXCEPTION 'commercial.version-immutable: a versão publicada é imutável (%)', TG_OP USING ERRCODE = 'P0001';
                    END IF;
                    IF TG_OP = 'DELETE' THEN
                        RETURN OLD;
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                CREATE TRIGGER trg_license_price_versions_guard BEFORE INSERT OR UPDATE OR DELETE ON identity.license_price_table_versions
                    FOR EACH ROW EXECUTE FUNCTION identity.license_price_versions_guard();

                CREATE FUNCTION identity.license_price_bands_guard() RETURNS trigger LANGUAGE plpgsql AS $fn$
                DECLARE
                    situacao integer;
                BEGIN
                    IF TG_OP IN ('UPDATE', 'DELETE') THEN
                        SELECT status INTO situacao FROM identity.license_price_table_versions WHERE id = OLD.version_id FOR SHARE;
                        IF situacao = 2 THEN
                            RAISE EXCEPTION 'commercial.version-immutable: faixa de versão publicada não muda (%)', TG_OP USING ERRCODE = 'P0001';
                        END IF;
                    END IF;
                    IF TG_OP IN ('INSERT', 'UPDATE') THEN
                        SELECT status INTO situacao FROM identity.license_price_table_versions WHERE id = NEW.version_id FOR SHARE;
                        IF situacao = 2 THEN
                            RAISE EXCEPTION 'commercial.version-immutable: versão publicada não recebe faixa (%)', TG_OP USING ERRCODE = 'P0001';
                        END IF;
                        RETURN NEW;
                    END IF;
                    RETURN OLD;
                END
                $fn$;

                CREATE TRIGGER trg_license_price_bands_guard BEFORE INSERT OR UPDATE OR DELETE ON identity.license_price_bands
                    FOR EACH ROW EXECUTE FUNCTION identity.license_price_bands_guard();

                CREATE TRIGGER trg_license_price_tables_no_truncate BEFORE TRUNCATE ON identity.license_price_tables
                    FOR EACH STATEMENT EXECUTE FUNCTION identity.license_refuse_truncate('commercial.version-immutable');
                CREATE TRIGGER trg_license_price_versions_no_truncate BEFORE TRUNCATE ON identity.license_price_table_versions
                    FOR EACH STATEMENT EXECUTE FUNCTION identity.license_refuse_truncate('commercial.version-immutable');
                CREATE TRIGGER trg_license_price_bands_no_truncate BEFORE TRUNCATE ON identity.license_price_bands
                    FOR EACH STATEMENT EXECUTE FUNCTION identity.license_refuse_truncate('commercial.version-immutable');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Plano 07.2A §12: sem Down destrutivo. As tabelas são aditivas (a versão anterior do código não as lê); remoção física só por migration própria autorizada.
            throw new NotSupportedException("Licensing01PriceTables não tem reversão destrutiva: remova as tabelas comerciais só por migration própria autorizada.");
        }
    }
}

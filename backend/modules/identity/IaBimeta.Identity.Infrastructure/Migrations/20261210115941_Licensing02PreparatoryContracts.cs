using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IaBimeta.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Licensing02PreparatoryContracts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "license_contracts",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    currency_code = table.Column<string>(type: "character(3)", nullable: false),
                    price_table_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price_table_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    licensed_quantity = table.Column<int>(type: "integer", nullable: false),
                    planned_start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    planned_end_date = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    discarded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    discarded_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_license_contracts", x => x.id);
                    table.CheckConstraint("ck_license_contracts_currency", "currency_code ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_license_contracts_dates", "planned_end_date IS NULL OR planned_end_date >= planned_start_date");
                    table.CheckConstraint("ck_license_contracts_quantity", "licensed_quantity BETWEEN 1 AND 100000");
                    table.CheckConstraint("ck_license_contracts_status", "status IN (1, 9)");
                    table.ForeignKey(
                        name: "FK_license_contracts_license_price_table_versions_price_table_~",
                        column: x => x.price_table_version_id,
                        principalSchema: "identity",
                        principalTable: "license_price_table_versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_license_contracts_license_price_tables_price_table_id",
                        column: x => x.price_table_id,
                        principalSchema: "identity",
                        principalTable: "license_price_tables",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "license_contract_history",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    recorded_on = table.Column<DateOnly>(type: "date", nullable: false),
                    commercial_time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    calculation_rule_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    composition_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_license_contract_history", x => x.id);
                    table.ForeignKey(
                        name: "FK_license_contract_history_license_contracts_contract_id",
                        column: x => x.contract_id,
                        principalSchema: "identity",
                        principalTable: "license_contracts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "license_special_conditions",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    percent = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recorded_on = table.Column<DateOnly>(type: "date", nullable: false),
                    end_scheduled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    end_scheduled_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    end_scheduled_on = table.Column<DateOnly>(type: "date", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cancelled_on = table.Column<DateOnly>(type: "date", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_license_special_conditions", x => x.id);
                    table.CheckConstraint("ck_license_special_conditions_from_day1", "EXTRACT(DAY FROM valid_from) = 1");
                    table.CheckConstraint("ck_license_special_conditions_kind", "(kind = 1 AND percent IS NOT NULL AND amount IS NULL AND percent > 0 AND percent <= 100) OR (kind = 2 AND percent IS NULL AND amount IS NOT NULL AND amount > 0) OR (kind = 3 AND percent IS NULL AND amount IS NOT NULL AND amount >= 0)");
                    table.CheckConstraint("ck_license_special_conditions_range", "valid_until IS NULL OR valid_until > valid_from");
                    table.CheckConstraint("ck_license_special_conditions_status", "status IN (1, 2)");
                    table.CheckConstraint("ck_license_special_conditions_until_day1", "valid_until IS NULL OR EXTRACT(DAY FROM valid_until) = 1");
                    table.ForeignKey(
                        name: "FK_license_special_conditions_license_contracts_contract_id",
                        column: x => x.contract_id,
                        principalSchema: "identity",
                        principalTable: "license_contracts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_license_contract_history_sequence",
                schema: "identity",
                table: "license_contract_history",
                columns: new[] { "contract_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_license_contracts_price_table_id",
                schema: "identity",
                table: "license_contracts",
                column: "price_table_id");

            migrationBuilder.CreateIndex(
                name: "IX_license_contracts_price_table_version_id",
                schema: "identity",
                table: "license_contracts",
                column: "price_table_version_id");

            migrationBuilder.CreateIndex(
                name: "ux_license_contracts_open_per_tenant",
                schema: "identity",
                table: "license_contracts",
                column: "tenant_id",
                unique: true,
                filter: "status = 1");

            migrationBuilder.CreateIndex(
                name: "ix_license_special_conditions_contract_from",
                schema: "identity",
                table: "license_special_conditions",
                columns: new[] { "contract_id", "valid_from" });

            // Etapa 07.2A (B2, DE-E07-H01, H03, H10; ajuste técnico 4). O contrato nunca é excluído (só descartado) e o descartado não volta; condições sem sobreposição e com valores imutáveis; histórico somente acréscimo.
            // NÃO SOBREPOSIÇÃO SEM EXTENSÃO (sem btree_gist): o gatilho de condição primeiro ATUALIZA a linha do contrato (contador condition_seq) e só depois procura sobreposição entre as registradas. Em READ COMMITTED a segunda
            // transação espera a primeira e, depois do commit, a consulta (snapshot novo por instrução) a enxerga e recusa; em REPEATABLE READ/SERIALIZABLE a segunda falha por serialização (40001). Vale também para SQL direto.
            migrationBuilder.Sql("""
                ALTER TABLE identity.license_contracts ADD COLUMN condition_seq bigint NOT NULL DEFAULT 0;

                CREATE FUNCTION identity.license_contracts_guard() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'commercial.contract-not-editable: contrato comercial não é excluído (é descartado)' USING ERRCODE = 'P0001';
                    END IF;
                    IF OLD.status = 9 AND (NEW.status IS DISTINCT FROM OLD.status OR NEW.licensed_quantity IS DISTINCT FROM OLD.licensed_quantity
                        OR NEW.price_table_version_id IS DISTINCT FROM OLD.price_table_version_id OR NEW.planned_start_date IS DISTINCT FROM OLD.planned_start_date
                        OR NEW.planned_end_date IS DISTINCT FROM OLD.planned_end_date) THEN
                        RAISE EXCEPTION 'commercial.contract-not-editable: contrato descartado não muda' USING ERRCODE = 'P0001';
                    END IF;
                    IF NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.currency_code IS DISTINCT FROM OLD.currency_code THEN
                        RAISE EXCEPTION 'commercial.contract-not-editable: empresa e moeda do contrato são imutáveis' USING ERRCODE = 'P0001';
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                CREATE TRIGGER trg_license_contracts_guard BEFORE UPDATE OR DELETE ON identity.license_contracts
                    FOR EACH ROW EXECUTE FUNCTION identity.license_contracts_guard();

                CREATE FUNCTION identity.license_conditions_guard() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'commercial.condition-not-cancellable: condição especial não é excluída (é cancelada ou encerrada)' USING ERRCODE = 'P0001';
                    END IF;
                    IF TG_OP = 'UPDATE' THEN
                        IF OLD.status = 2 THEN
                            RAISE EXCEPTION 'commercial.condition-not-cancellable: condição cancelada não muda' USING ERRCODE = 'P0001';
                        END IF;
                        IF NEW.contract_id IS DISTINCT FROM OLD.contract_id OR NEW.tenant_id IS DISTINCT FROM OLD.tenant_id OR NEW.kind IS DISTINCT FROM OLD.kind
                            OR NEW.percent IS DISTINCT FROM OLD.percent OR NEW.amount IS DISTINCT FROM OLD.amount OR NEW.valid_from IS DISTINCT FROM OLD.valid_from
                            OR NEW.recorded_on IS DISTINCT FROM OLD.recorded_on THEN
                            RAISE EXCEPTION 'commercial.condition-alignment: valores e início de condição registrada não mudam (troca = encerrar + registrar nova)' USING ERRCODE = 'P0001';
                        END IF;
                    END IF;

                    -- Trava e toca a linha do contrato ANTES de verificar a sobreposição.
                    UPDATE identity.license_contracts SET condition_seq = condition_seq + 1 WHERE id = NEW.contract_id;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'commercial.invalid-input: contrato inexistente' USING ERRCODE = 'P0001';
                    END IF;

                    IF NEW.status = 1 AND EXISTS (
                        SELECT 1 FROM identity.license_special_conditions c
                        WHERE c.contract_id = NEW.contract_id AND c.id <> NEW.id AND c.status = 1
                          AND (c.valid_until IS NULL OR NEW.valid_from < c.valid_until)
                          AND (NEW.valid_until IS NULL OR c.valid_from < NEW.valid_until)) THEN
                        RAISE EXCEPTION 'commercial.condition-overlap: já existe condição registrada no período' USING ERRCODE = 'P0001';
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                CREATE TRIGGER trg_license_conditions_guard BEFORE INSERT OR UPDATE OR DELETE ON identity.license_special_conditions
                    FOR EACH ROW EXECUTE FUNCTION identity.license_conditions_guard();

                CREATE FUNCTION identity.license_history_append_only() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    RAISE EXCEPTION 'commercial.history-append-only: o histórico comercial só recebe novas entradas (%)', TG_OP USING ERRCODE = 'P0001';
                END
                $fn$;

                CREATE TRIGGER trg_license_history_append_only BEFORE UPDATE OR DELETE ON identity.license_contract_history
                    FOR EACH ROW EXECUTE FUNCTION identity.license_history_append_only();

                CREATE TRIGGER trg_license_history_no_truncate BEFORE TRUNCATE ON identity.license_contract_history
                    FOR EACH STATEMENT EXECUTE FUNCTION identity.license_refuse_truncate('commercial.history-append-only');
                CREATE TRIGGER trg_license_contracts_no_truncate BEFORE TRUNCATE ON identity.license_contracts
                    FOR EACH STATEMENT EXECUTE FUNCTION identity.license_refuse_truncate('commercial.contract-not-editable');
                CREATE TRIGGER trg_license_conditions_no_truncate BEFORE TRUNCATE ON identity.license_special_conditions
                    FOR EACH STATEMENT EXECUTE FUNCTION identity.license_refuse_truncate('commercial.condition-not-cancellable');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Plano 07.2A §12: sem Down destrutivo (histórico comercial é LegalRecord). Remoção só por migration própria autorizada.
            throw new NotSupportedException("Licensing02PreparatoryContracts não tem reversão destrutiva: remova as tabelas comerciais só por migration própria autorizada.");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleverWeb.Migrations
{
    /// <inheritdoc />
    public partial class DespesasPagasERecorrentes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DataVencimento",
                table: "Despesa",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            // As despesas anteriores já eram tratadas como pagamentos no caixa.
            migrationBuilder.Sql("""
                UPDATE "Despesa" SET "DataVencimento" = "DataPagamento";
                UPDATE "Despesa" SET "GeradaNoFechamento" = 1
                WHERE "CaixaId" > 0 AND (
                    "Descricao" LIKE '10^% - Saída para convenção%' ESCAPE '^' OR
                    "Descricao" LIKE '40^% - Saída para sede%' ESCAPE '^' OR
                    "Descricao" LIKE '30^% - Auxílo eclesiástico%' ESCAPE '^' OR
                    "Descricao" LIKE 'Secretaria de missões IEADA%');
                """);

            migrationBuilder.AlterColumn<DateTime>(
                name: "DataPagamento",
                table: "Despesa",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "TEXT");

            migrationBuilder.AddColumn<int>(
                name: "NumeroParcela",
                table: "Despesa",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuantidadeParcelas",
                table: "Despesa",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RecorrenciaId",
                table: "Despesa",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TipoRepeticao",
                table: "Despesa",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "RecorrenciaDespesa",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TenantId = table.Column<int>(type: "INTEGER", nullable: false),
                    Descricao = table.Column<string>(type: "TEXT", nullable: false),
                    Valor = table.Column<decimal>(type: "TEXT", nullable: false),
                    CaixaSaida = table.Column<int>(type: "INTEGER", nullable: false),
                    FornecedorId = table.Column<int>(type: "INTEGER", nullable: false),
                    DiaVencimento = table.Column<int>(type: "INTEGER", nullable: false),
                    ProximoVencimento = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecorrenciaDespesa", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecorrenciaDespesa_Fornecedor_FornecedorId",
                        column: x => x.FornecedorId,
                        principalTable: "Fornecedor",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RecorrenciaDespesa_Tenant_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Despesa_RecorrenciaId",
                table: "Despesa",
                column: "RecorrenciaId");

            migrationBuilder.CreateIndex(
                name: "IX_RecorrenciaDespesa_FornecedorId",
                table: "RecorrenciaDespesa",
                column: "FornecedorId");

            migrationBuilder.CreateIndex(
                name: "IX_RecorrenciaDespesa_TenantId_ProximoVencimento",
                table: "RecorrenciaDespesa",
                columns: new[] { "TenantId", "ProximoVencimento" });

            migrationBuilder.AddForeignKey(
                name: "FK_Despesa_RecorrenciaDespesa_RecorrenciaId",
                table: "Despesa",
                column: "RecorrenciaId",
                principalTable: "RecorrenciaDespesa",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "Despesa" SET "DataPagamento" = "DataVencimento" WHERE "DataPagamento" IS NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Despesa_RecorrenciaDespesa_RecorrenciaId",
                table: "Despesa");

            migrationBuilder.DropTable(
                name: "RecorrenciaDespesa");

            migrationBuilder.DropIndex(
                name: "IX_Despesa_RecorrenciaId",
                table: "Despesa");

            migrationBuilder.DropColumn(
                name: "DataVencimento",
                table: "Despesa");

            migrationBuilder.DropColumn(
                name: "NumeroParcela",
                table: "Despesa");

            migrationBuilder.DropColumn(
                name: "QuantidadeParcelas",
                table: "Despesa");

            migrationBuilder.DropColumn(
                name: "RecorrenciaId",
                table: "Despesa");

            migrationBuilder.DropColumn(
                name: "TipoRepeticao",
                table: "Despesa");

            migrationBuilder.AlterColumn<DateTime>(
                name: "DataPagamento",
                table: "Despesa",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "TEXT",
                oldNullable: true);
        }
    }
}

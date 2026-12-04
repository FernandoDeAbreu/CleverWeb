using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CleverWeb.Migrations
{
    /// <inheritdoc />
    public partial class IdentificarSolicitacoesFinanceiras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Despesa_TenantId",
                table: "Despesa");

            migrationBuilder.DropIndex(
                name: "IX_Contribuicao_TenantId",
                table: "Contribuicao");

            migrationBuilder.AddColumn<Guid>(
                name: "SolicitacaoId",
                table: "Despesa",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SolicitacaoId",
                table: "Contribuicao",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Despesa_TenantId_SolicitacaoId",
                table: "Despesa",
                columns: new[] { "TenantId", "SolicitacaoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Contribuicao_TenantId_SolicitacaoId",
                table: "Contribuicao",
                columns: new[] { "TenantId", "SolicitacaoId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Despesa_TenantId_SolicitacaoId",
                table: "Despesa");

            migrationBuilder.DropIndex(
                name: "IX_Contribuicao_TenantId_SolicitacaoId",
                table: "Contribuicao");

            migrationBuilder.DropColumn(
                name: "SolicitacaoId",
                table: "Despesa");

            migrationBuilder.DropColumn(
                name: "SolicitacaoId",
                table: "Contribuicao");

            migrationBuilder.CreateIndex(
                name: "IX_Despesa_TenantId",
                table: "Despesa",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Contribuicao_TenantId",
                table: "Contribuicao",
                column: "TenantId");
        }
    }
}

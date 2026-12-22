using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Padelizou.Migrations
{
    /// <inheritdoc />
    public partial class CategoriaComRegraPropria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ForaDoRanking",
                table: "Categoria",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "GamesFinalProprio",
                table: "Categoria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GamesGruposProprio",
                table: "Categoria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GamesMataMataProprio",
                table: "Categoria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HorariosPreferidos",
                table: "Categoria",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PontosTieBreakFinalProprio",
                table: "Categoria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PontosTieBreakGruposProprio",
                table: "Categoria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PontosTieBreakMataMataProprio",
                table: "Categoria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SetsFinalProprio",
                table: "Categoria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SetsGruposProprio",
                table: "Categoria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SetsMataMataProprio",
                table: "Categoria",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TodosContraTodos",
                table: "Categoria",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ForaDoRanking",
                table: "Categoria");

            migrationBuilder.DropColumn(
                name: "GamesFinalProprio",
                table: "Categoria");

            migrationBuilder.DropColumn(
                name: "GamesGruposProprio",
                table: "Categoria");

            migrationBuilder.DropColumn(
                name: "GamesMataMataProprio",
                table: "Categoria");

            migrationBuilder.DropColumn(
                name: "HorariosPreferidos",
                table: "Categoria");

            migrationBuilder.DropColumn(
                name: "PontosTieBreakFinalProprio",
                table: "Categoria");

            migrationBuilder.DropColumn(
                name: "PontosTieBreakGruposProprio",
                table: "Categoria");

            migrationBuilder.DropColumn(
                name: "PontosTieBreakMataMataProprio",
                table: "Categoria");

            migrationBuilder.DropColumn(
                name: "SetsFinalProprio",
                table: "Categoria");

            migrationBuilder.DropColumn(
                name: "SetsGruposProprio",
                table: "Categoria");

            migrationBuilder.DropColumn(
                name: "SetsMataMataProprio",
                table: "Categoria");

            migrationBuilder.DropColumn(
                name: "TodosContraTodos",
                table: "Categoria");
        }
    }
}

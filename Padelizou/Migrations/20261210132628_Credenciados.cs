using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Padelizou.Migrations
{
    /// <inheritdoc />
    public partial class Credenciados : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GruposDeCredenciados",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    CategoriaPadraoId = table.Column<int>(type: "integer", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GruposDeCredenciados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GruposDeCredenciados_CategoriaPadrao_CategoriaPadraoId",
                        column: x => x.CategoriaPadraoId,
                        principalTable: "CategoriaPadrao",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "AvaliadoresDosCredenciados",
                columns: table => new
                {
                    GrupoId = table.Column<int>(type: "integer", nullable: false),
                    JogadorId = table.Column<int>(type: "integer", nullable: false),
                    NomeadoPorId = table.Column<int>(type: "integer", nullable: true),
                    NomeadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AvaliadoresDosCredenciados", x => new { x.GrupoId, x.JogadorId });
                    table.ForeignKey(
                        name: "FK_AvaliadoresDosCredenciados_GruposDeCredenciados_GrupoId",
                        column: x => x.GrupoId,
                        principalTable: "GruposDeCredenciados",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AvaliadoresDosCredenciados_Jogador_JogadorId",
                        column: x => x.JogadorId,
                        principalTable: "Jogador",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Credenciados",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    GrupoId = table.Column<int>(type: "integer", nullable: false),
                    JogadorId = table.Column<int>(type: "integer", nullable: false),
                    Situacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PedidoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    DecididoPorId = table.Column<int>(type: "integer", nullable: true),
                    DecididoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    Motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Credenciados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Credenciados_GruposDeCredenciados_GrupoId",
                        column: x => x.GrupoId,
                        principalTable: "GruposDeCredenciados",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Credenciados_Jogador_DecididoPorId",
                        column: x => x.DecididoPorId,
                        principalTable: "Jogador",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Credenciados_Jogador_JogadorId",
                        column: x => x.JogadorId,
                        principalTable: "Jogador",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AvaliadoresDosCredenciados_JogadorId",
                table: "AvaliadoresDosCredenciados",
                column: "JogadorId");

            migrationBuilder.CreateIndex(
                name: "IX_Credenciados_DecididoPorId",
                table: "Credenciados",
                column: "DecididoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_Credenciados_GrupoId_JogadorId",
                table: "Credenciados",
                columns: new[] { "GrupoId", "JogadorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Credenciados_JogadorId",
                table: "Credenciados",
                column: "JogadorId");

            migrationBuilder.CreateIndex(
                name: "IX_GruposDeCredenciados_CategoriaPadraoId",
                table: "GruposDeCredenciados",
                column: "CategoriaPadraoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AvaliadoresDosCredenciados");

            migrationBuilder.DropTable(
                name: "Credenciados");

            migrationBuilder.DropTable(
                name: "GruposDeCredenciados");
        }
    }
}

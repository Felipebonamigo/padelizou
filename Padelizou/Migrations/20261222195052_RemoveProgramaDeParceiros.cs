using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Padelizou.Migrations
{
    /// <inheritdoc />
    public partial class RemoveProgramaDeParceiros : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LeadsComerciais");

            migrationBuilder.DropTable(
                name: "RepassesAoParceiro");

            migrationBuilder.DropColumn(
                name: "IsParceiroComercial",
                table: "Jogador");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsParceiroComercial",
                table: "Jogador",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "LeadsComerciais",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClienteId = table.Column<int>(type: "integer", nullable: true),
                    ParceiroId = table.Column<int>(type: "integer", nullable: false),
                    Contato = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    FechadoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    MotivoPerda = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Observacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RegistradoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    RegistradoPorId = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Telefone = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    Tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeadsComerciais", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LeadsComerciais_Jogador_ClienteId",
                        column: x => x.ClienteId,
                        principalTable: "Jogador",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LeadsComerciais_Jogador_ParceiroId",
                        column: x => x.ParceiroId,
                        principalTable: "Jogador",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RepassesAoParceiro",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ParceiroId = table.Column<int>(type: "integer", nullable: false),
                    Observacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PagoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    RegistradoEm = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    RegistradoPorId = table.Column<int>(type: "integer", nullable: true),
                    Valor = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RepassesAoParceiro", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RepassesAoParceiro_Jogador_ParceiroId",
                        column: x => x.ParceiroId,
                        principalTable: "Jogador",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeadsComerciais_ClienteId",
                table: "LeadsComerciais",
                column: "ClienteId");

            migrationBuilder.CreateIndex(
                name: "IX_LeadsComerciais_ParceiroId",
                table: "LeadsComerciais",
                column: "ParceiroId");

            migrationBuilder.CreateIndex(
                name: "IX_LeadsComerciais_Telefone",
                table: "LeadsComerciais",
                column: "Telefone");

            migrationBuilder.CreateIndex(
                name: "IX_RepassesAoParceiro_ParceiroId",
                table: "RepassesAoParceiro",
                column: "ParceiroId");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Selcuk.Identity.Data.Migrations
{
    /// <inheritdoc />
    public partial class BolumGorevAtamalari : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BolumGorevAtamalari",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Fakulte = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Bolum = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Sicil = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Rol = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    AtayanKullaniciId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    AtamaZamaniUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BolumGorevAtamalari", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BolumGorevAtamalari_Fakulte_Bolum_Sicil_Rol",
                table: "BolumGorevAtamalari",
                columns: new[] { "Fakulte", "Bolum", "Sicil", "Rol" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BolumGorevAtamalari");
        }
    }
}

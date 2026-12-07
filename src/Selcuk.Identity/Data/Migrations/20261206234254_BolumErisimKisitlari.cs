using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Selcuk.Identity.Data.Migrations
{
    /// <inheritdoc />
    public partial class BolumErisimKisitlari : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BolumErisimKisitlari",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Fakulte = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Bolum = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    ClientId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Rol = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    KapatanKullaniciId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    KapatmaZamaniUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BolumErisimKisitlari", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BolumErisimKisitlari_Fakulte_Bolum_ClientId_Rol",
                table: "BolumErisimKisitlari",
                columns: new[] { "Fakulte", "Bolum", "ClientId", "Rol" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BolumErisimKisitlari");
        }
    }
}

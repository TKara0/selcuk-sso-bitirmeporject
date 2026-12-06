using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Selcuk.Identity.Data.Migrations
{
    /// <inheritdoc />
    public partial class BolumSartDegerleri : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BolumSartDegerleri",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Fakulte = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Bolum = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Uygulama = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Anahtar = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Deger = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    DegistirenKullaniciId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    DegisiklikZamaniUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BolumSartDegerleri", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BolumSartDegerleri_Fakulte_Bolum_Uygulama_Anahtar",
                table: "BolumSartDegerleri",
                columns: new[] { "Fakulte", "Bolum", "Uygulama", "Anahtar" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BolumSartDegerleri");
        }
    }
}

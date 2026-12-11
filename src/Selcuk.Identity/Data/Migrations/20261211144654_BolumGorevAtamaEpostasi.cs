using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Selcuk.Identity.Data.Migrations
{
    /// <summary>
    /// Fakülte API 2.1.0: personel sicille değil e-postayla tanınır. Görev atamalarına Eposta sütunu eklenir; eski sicil
    /// kayıtları, sicil claim'i tek bir kurumsal hesaba (AspNetUserLogins "KurumsalHesap", ProviderKey = e-posta)
    /// bağlanabiliyorsa o e-postaya taşınır. Eşlenemeyen kayıtlar silinmez: Eposta boş kalır, ekranda gösterilmez ve
    /// uygulanmaz. SQL hem SQL Server hem SQLite'ta çalışır (testler aynı metni çalıştırır).
    /// </summary>
    public partial class BolumGorevAtamaEpostasi : Migration
    {
        /// <summary>Sicil → e-posta: yalnızca tek bir kurumsal e-postaya bağlanan sicil taşınır.</summary>
        public const string TasimaSql = """
            UPDATE BolumGorevAtamalari SET Eposta = (
                SELECT MIN(l.ProviderKey) FROM AspNetUserClaims c
                INNER JOIN AspNetUserLogins l ON l.UserId = c.UserId AND l.LoginProvider = 'KurumsalHesap'
                WHERE c.ClaimType = 'sicil' AND c.ClaimValue = BolumGorevAtamalari.Sicil
                HAVING COUNT(DISTINCT l.ProviderKey) = 1)
            WHERE Eposta IS NULL AND Sicil IS NOT NULL
            """;

        /// <summary>Aynı kişiye taşınan yinelenen atamada en eski kayıt e-postayı alır; diğerleri eşlenmemiş kalır.</summary>
        public const string TekillestirmeSql = """
            UPDATE BolumGorevAtamalari SET Eposta = NULL
            WHERE Eposta IS NOT NULL AND EXISTS (
                SELECT 1 FROM BolumGorevAtamalari d
                WHERE d.Eposta = BolumGorevAtamalari.Eposta AND d.Fakulte = BolumGorevAtamalari.Fakulte
                    AND d.Bolum = BolumGorevAtamalari.Bolum AND d.Rol = BolumGorevAtamalari.Rol
                    AND d.Id < BolumGorevAtamalari.Id)
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BolumGorevAtamalari_Fakulte_Bolum_Sicil_Rol",
                table: "BolumGorevAtamalari");

            migrationBuilder.AlterColumn<string>(
                name: "Sicil",
                table: "BolumGorevAtamalari",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(32)",
                oldMaxLength: 32);

            migrationBuilder.AddColumn<string>(
                name: "Eposta",
                table: "BolumGorevAtamalari",
                type: "nvarchar(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.Sql(TasimaSql);
            migrationBuilder.Sql(TekillestirmeSql);

            migrationBuilder.CreateIndex(
                name: "IX_BolumGorevAtamalari_Fakulte_Bolum_Eposta_Rol",
                table: "BolumGorevAtamalari",
                columns: new[] { "Fakulte", "Bolum", "Eposta", "Rol" },
                unique: true,
                filter: "[Eposta] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BolumGorevAtamalari_Fakulte_Bolum_Sicil_Rol",
                table: "BolumGorevAtamalari",
                columns: new[] { "Fakulte", "Bolum", "Sicil", "Rol" },
                unique: true,
                filter: "[Sicil] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Sicilsiz (e-postayla yazılmış) atamalar eski şemada temsil edilemez.
            migrationBuilder.Sql("DELETE FROM BolumGorevAtamalari WHERE Sicil IS NULL");

            migrationBuilder.DropIndex(
                name: "IX_BolumGorevAtamalari_Fakulte_Bolum_Eposta_Rol",
                table: "BolumGorevAtamalari");

            migrationBuilder.DropIndex(
                name: "IX_BolumGorevAtamalari_Fakulte_Bolum_Sicil_Rol",
                table: "BolumGorevAtamalari");

            migrationBuilder.DropColumn(
                name: "Eposta",
                table: "BolumGorevAtamalari");

            migrationBuilder.AlterColumn<string>(
                name: "Sicil",
                table: "BolumGorevAtamalari",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BolumGorevAtamalari_Fakulte_Bolum_Sicil_Rol",
                table: "BolumGorevAtamalari",
                columns: new[] { "Fakulte", "Bolum", "Sicil", "Rol" },
                unique: true);
        }
    }
}

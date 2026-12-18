using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class NormalizeFileUrls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // URL de fichiers enregistrées avant le correctif FileUrls.ToStored avec l'adresse utilisée pour l'envoi
            // (http://localhost:…, http://10.0.2.2:…, IP locale) : on ne garde que le chemin, servi par l'API.
            migrationBuilder.Sql("UPDATE product_photos SET url = substr(url, instr(url, '/uploads/')) WHERE (url LIKE 'http://%' OR url LIKE 'https://%') AND instr(url, '/uploads/') > 0;");
            migrationBuilder.Sql("UPDATE stores SET logo_url = substr(logo_url, instr(logo_url, '/uploads/')) WHERE (logo_url LIKE 'http://%' OR logo_url LIKE 'https://%') AND instr(logo_url, '/uploads/') > 0;");
            migrationBuilder.Sql("UPDATE stores SET facade_photo_url = substr(facade_photo_url, instr(facade_photo_url, '/uploads/')) WHERE (facade_photo_url LIKE 'http://%' OR facade_photo_url LIKE 'https://%') AND instr(facade_photo_url, '/uploads/') > 0;");
            migrationBuilder.Sql("UPDATE store_documents SET file_url = substr(file_url, instr(file_url, '/api/v1/files/private/')) WHERE (file_url LIKE 'http://%' OR file_url LIKE 'https://%') AND instr(file_url, '/api/v1/files/private/') > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rien à défaire : l'adresse d'origine n'est pas récupérable et le chemin seul reste valide.
        }
    }
}

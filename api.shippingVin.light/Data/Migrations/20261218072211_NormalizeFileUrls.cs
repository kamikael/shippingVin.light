using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations
{
    /// <inheritdoc />
    public partial class NormalizeFileUrls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // URL de fichiers enregistrées avant le correctif FileUrls.ToStored avec l'adresse utilisée pour l'envoi
            // (http://localhost:…, http://10.0.2.2:…, IP locale) : on ne garde que le chemin, servi par l'API.
            migrationBuilder.Sql("UPDATE product_photos SET url = substr(url, strpos(url, '/uploads/')) WHERE url ~* '^https?://' AND strpos(url, '/uploads/') > 0;");
            migrationBuilder.Sql("UPDATE stores SET logo_url = substr(logo_url, strpos(logo_url, '/uploads/')) WHERE logo_url ~* '^https?://' AND strpos(logo_url, '/uploads/') > 0;");
            migrationBuilder.Sql("UPDATE stores SET facade_photo_url = substr(facade_photo_url, strpos(facade_photo_url, '/uploads/')) WHERE facade_photo_url ~* '^https?://' AND strpos(facade_photo_url, '/uploads/') > 0;");
            migrationBuilder.Sql("UPDATE store_documents SET file_url = substr(file_url, strpos(file_url, '/api/v1/files/private/')) WHERE file_url ~* '^https?://' AND strpos(file_url, '/api/v1/files/private/') > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rien à défaire : l'adresse d'origine n'est pas récupérable et le chemin seul reste valide.
        }
    }
}

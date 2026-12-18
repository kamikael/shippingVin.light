using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddUserCity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Écrit à la main : AddColumn + AddForeignKey font reconstruire toute la table « users » par EF
            // (copie, suppression, renommage) hors transaction. SQLite sait ajouter directement une colonne
            // nullable avec sa clé étrangère : même schéma, sans reconstruction.
            migrationBuilder.Sql(
                "ALTER TABLE \"users\" ADD COLUMN \"city_id\" TEXT NULL " +
                "CONSTRAINT \"fk_users_cities_city_id\" REFERENCES \"cities\" (\"id\") ON DELETE RESTRICT;");

            migrationBuilder.CreateIndex(
                name: "ix_users_city_id",
                table: "users",
                column: "city_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_users_cities_city_id",
                table: "users");

            migrationBuilder.DropIndex(
                name: "ix_users_city_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "city_id",
                table: "users");
        }
    }
}

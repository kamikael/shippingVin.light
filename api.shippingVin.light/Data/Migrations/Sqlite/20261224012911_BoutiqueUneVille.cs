using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class BoutiqueUneVille : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Ville actuelle de chaque magasin, gardée de côté avant la suppression de store_cities.
            migrationBuilder.Sql("CREATE TABLE tmp_store_city AS SELECT store_id, city_id FROM store_cities;");

            migrationBuilder.DropTable(
                name: "store_cities");

            migrationBuilder.DropIndex(
                name: "ix_stores_status",
                table: "stores");

            migrationBuilder.AddColumn<Guid>(
                name: "city_id",
                table: "stores",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Une seule ville par magasin : on reprend celle de store_cities (la première si un magasin en avait plusieurs).
            migrationBuilder.Sql(
                "UPDATE stores SET city_id = (SELECT t.city_id FROM tmp_store_city t WHERE t.store_id = stores.id ORDER BY t.city_id LIMIT 1);");
            migrationBuilder.Sql("DROP TABLE tmp_store_city;");

            migrationBuilder.CreateIndex(
                name: "ix_stores_city_id_status",
                table: "stores",
                columns: new[] { "city_id", "status" });

            migrationBuilder.AddForeignKey(
                name: "fk_stores_cities_city_id",
                table: "stores",
                column: "city_id",
                principalTable: "cities",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_stores_cities_city_id",
                table: "stores");

            migrationBuilder.DropIndex(
                name: "ix_stores_city_id_status",
                table: "stores");

            migrationBuilder.DropColumn(
                name: "city_id",
                table: "stores");

            migrationBuilder.CreateTable(
                name: "store_cities",
                columns: table => new
                {
                    store_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    city_id = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_store_cities", x => new { x.store_id, x.city_id });
                    table.ForeignKey(
                        name: "fk_store_cities_cities_city_id",
                        column: x => x.city_id,
                        principalTable: "cities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_store_cities_stores_store_id",
                        column: x => x.store_id,
                        principalTable: "stores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_stores_status",
                table: "stores",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_store_cities_city_id",
                table: "store_cities",
                column: "city_id");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAdresses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "delivery_radius_km",
                table: "cities",
                type: "integer",
                nullable: false,
                defaultValue: 25); // rayon par défaut des villes existantes (contrainte 1 à 100 km)

            migrationBuilder.CreateTable(
                name: "client_addresses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    city_id = table.Column<Guid>(type: "uuid", nullable: false),
                    district = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    street = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    details = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    latitude = table.Column<double>(type: "double precision", nullable: true),
                    longitude = table.Column<double>(type: "double precision", nullable: true),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_addresses", x => x.id);
                    table.CheckConstraint("ck_client_addresses_position", "(latitude IS NULL) = (longitude IS NULL)");
                    table.ForeignKey(
                        name: "fk_client_addresses_cities_city_id",
                        column: x => x.city_id,
                        principalTable: "cities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_client_addresses_users_client_id",
                        column: x => x.client_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "cities",
                keyColumn: "id",
                keyValue: new Guid("0193b6a0-0000-7000-8000-0000000000c1"),
                column: "delivery_radius_km",
                value: 25);

            migrationBuilder.UpdateData(
                table: "cities",
                keyColumn: "id",
                keyValue: new Guid("0193b6a0-0000-7000-8000-0000000000c2"),
                column: "delivery_radius_km",
                value: 25);

            migrationBuilder.AddCheckConstraint(
                name: "ck_cities_delivery_radius",
                table: "cities",
                sql: "delivery_radius_km BETWEEN 1 AND 100");

            migrationBuilder.CreateIndex(
                name: "ix_client_addresses_city_id",
                table: "client_addresses",
                column: "city_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_addresses_client_id",
                table: "client_addresses",
                column: "client_id");

            migrationBuilder.CreateIndex(
                name: "ux_client_addresses_one_default",
                table: "client_addresses",
                column: "client_id",
                unique: true,
                filter: "is_default");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_addresses");

            migrationBuilder.DropCheckConstraint(
                name: "ck_cities_delivery_radius",
                table: "cities");

            migrationBuilder.DropColumn(
                name: "delivery_radius_km",
                table: "cities");
        }
    }
}

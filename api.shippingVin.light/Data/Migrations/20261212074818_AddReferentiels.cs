using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace api.shippingVin.light.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReferentiels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "cities",
                keyColumn: "id",
                keyValue: new Guid("0193b6a0-0000-7000-8000-0000000000c3"));

            migrationBuilder.AddColumn<decimal>(
                name: "delivery_fee",
                table: "cities",
                type: "numeric(10,0)",
                precision: 10,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<double>(
                name: "latitude",
                table: "cities",
                type: "double precision",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "longitude",
                table: "cities",
                type: "double precision",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<int>(
                name: "status",
                table: "cities",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Conversion sans perte : is_active = true → Active (1), false → ComingSoon (2).
            migrationBuilder.Sql("UPDATE cities SET status = CASE WHEN is_active THEN 1 ELSE 2 END;");

            migrationBuilder.DropColumn(
                name: "is_active",
                table: "cities");

            migrationBuilder.CreateTable(
                name: "categories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    group = table.Column<int>(type: "integer", nullable: false),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_categories", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "platform_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    commission_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    minimum_age = table.Column<int>(type: "integer", nullable: false),
                    store_acceptance_timeout_minutes = table.Column<int>(type: "integer", nullable: false),
                    driver_search_timeout_minutes = table.Column<int>(type: "integer", nullable: false),
                    mtn_mobile_money_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    orange_money_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    cash_on_delivery_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    updated_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_platform_settings", x => x.id);
                    table.CheckConstraint("ck_platform_settings_commission", "commission_percent BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_platform_settings_singleton", "id = '0193b6a0-0000-7000-8000-000000000501'");
                    table.ForeignKey(
                        name: "fk_platform_settings_users_updated_by_id",
                        column: x => x.updated_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "categories",
                columns: new[] { "id", "created_at", "display_order", "group", "is_active", "name", "updated_at" },
                values: new object[,]
                {
                    { new Guid("0193b6a0-0000-7000-8000-000000000101"), new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), 1, 1, true, "Vin rouge", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("0193b6a0-0000-7000-8000-000000000102"), new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), 2, 1, true, "Vin blanc", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("0193b6a0-0000-7000-8000-000000000103"), new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), 3, 1, true, "Vin rosé", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("0193b6a0-0000-7000-8000-000000000104"), new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), 4, 3, true, "Champagne", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("0193b6a0-0000-7000-8000-000000000105"), new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), 5, 1, true, "Vin pétillant", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("0193b6a0-0000-7000-8000-000000000106"), new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), 6, 2, true, "Bière", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("0193b6a0-0000-7000-8000-000000000107"), new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), 7, 4, true, "Coffrets", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.UpdateData(
                table: "cities",
                keyColumn: "id",
                keyValue: new Guid("0193b6a0-0000-7000-8000-0000000000c1"),
                columns: new[] { "delivery_fee", "latitude", "longitude", "status" },
                values: new object[] { 1000m, 4.0510999999999999, 9.7678999999999991, 1 });

            migrationBuilder.UpdateData(
                table: "cities",
                keyColumn: "id",
                keyValue: new Guid("0193b6a0-0000-7000-8000-0000000000c2"),
                columns: new[] { "delivery_fee", "latitude", "longitude", "status" },
                values: new object[] { 1000m, 3.8479999999999999, 11.5021, 1 });

            migrationBuilder.InsertData(
                table: "platform_settings",
                columns: new[] { "id", "cash_on_delivery_enabled", "commission_percent", "created_at", "driver_search_timeout_minutes", "minimum_age", "mtn_mobile_money_enabled", "orange_money_enabled", "store_acceptance_timeout_minutes", "updated_at", "updated_by_id" },
                values: new object[] { new Guid("0193b6a0-0000-7000-8000-000000000501"), true, 10m, new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), 15, 18, true, true, 10, new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), null });

            migrationBuilder.CreateIndex(
                name: "ix_cities_status",
                table: "cities",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_categories_is_active_display_order",
                table: "categories",
                columns: new[] { "is_active", "display_order" });

            migrationBuilder.CreateIndex(
                name: "ix_categories_name",
                table: "categories",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_platform_settings_updated_by_id",
                table: "platform_settings",
                column: "updated_by_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "categories");

            migrationBuilder.DropTable(
                name: "platform_settings");

            migrationBuilder.DropIndex(
                name: "ix_cities_status",
                table: "cities");

            migrationBuilder.DropColumn(
                name: "delivery_fee",
                table: "cities");

            migrationBuilder.DropColumn(
                name: "latitude",
                table: "cities");

            migrationBuilder.DropColumn(
                name: "longitude",
                table: "cities");

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                table: "cities",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE cities SET is_active = (status = 1);");

            migrationBuilder.DropColumn(
                name: "status",
                table: "cities");

            migrationBuilder.UpdateData(
                table: "cities",
                keyColumn: "id",
                keyValue: new Guid("0193b6a0-0000-7000-8000-0000000000c1"),
                column: "is_active",
                value: true);

            migrationBuilder.UpdateData(
                table: "cities",
                keyColumn: "id",
                keyValue: new Guid("0193b6a0-0000-7000-8000-0000000000c2"),
                column: "is_active",
                value: true);

            migrationBuilder.InsertData(
                table: "cities",
                columns: new[] { "id", "country_code", "created_at", "is_active", "name", "time_zone_id", "updated_at" },
                values: new object[] { new Guid("0193b6a0-0000-7000-8000-0000000000c3"), "CM", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc), false, "Kribi", "Africa/Douala", new DateTime(2026, 12, 12, 0, 0, 0, 0, DateTimeKind.Utc) });
        }
    }
}

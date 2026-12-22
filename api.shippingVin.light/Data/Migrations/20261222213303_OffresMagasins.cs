using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations
{
    /// <inheritdoc />
    public partial class OffresMagasins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "weekly_offer_details",
                table: "platform_settings");

            migrationBuilder.DropColumn(
                name: "weekly_offer_ends_on",
                table: "platform_settings");

            migrationBuilder.DropColumn(
                name: "weekly_offer_title",
                table: "platform_settings");

            migrationBuilder.CreateTable(
                name: "store_offers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    store_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    details = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ends_on = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_store_offers", x => x.id);
                    table.ForeignKey(
                        name: "fk_store_offers_stores_store_id",
                        column: x => x.store_id,
                        principalTable: "stores",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_store_offers_ends_on",
                table: "store_offers",
                column: "ends_on");

            migrationBuilder.CreateIndex(
                name: "ux_store_offers_store_id",
                table: "store_offers",
                column: "store_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "store_offers");

            migrationBuilder.AddColumn<string>(
                name: "weekly_offer_details",
                table: "platform_settings",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "weekly_offer_ends_on",
                table: "platform_settings",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "weekly_offer_title",
                table: "platform_settings",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.UpdateData(
                table: "platform_settings",
                keyColumn: "id",
                keyValue: new Guid("0193b6a0-0000-7000-8000-000000000501"),
                columns: new[] { "weekly_offer_details", "weekly_offer_ends_on", "weekly_offer_title" },
                values: new object[] { null, null, null });
        }
    }
}

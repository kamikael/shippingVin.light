using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOffreSemaine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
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
        }
    }
}

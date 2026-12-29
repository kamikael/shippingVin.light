using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLivraisonEstimee : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "average_preparation_minutes",
                table: "stores",
                type: "integer",
                nullable: false,
                defaultValue: 15);

            migrationBuilder.AddColumn<DateTime>(
                name: "ready_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "average_delivery_minutes",
                table: "drivers",
                type: "integer",
                nullable: false,
                defaultValue: 25);

            // Commandes déjà prêtes (statut 9) : leur dernière modification est le passage à « prête ».
            migrationBuilder.Sql("UPDATE orders SET ready_at = updated_at WHERE status = 9;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "average_preparation_minutes",
                table: "stores");

            migrationBuilder.DropColumn(
                name: "ready_at",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "average_delivery_minutes",
                table: "drivers");
        }
    }
}

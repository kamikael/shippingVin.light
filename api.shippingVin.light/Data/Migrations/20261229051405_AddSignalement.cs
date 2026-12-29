using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSignalement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Le motif d'échec passe d'un texte libre à une liste fixe : aucun texte ne se convertit, la colonne est recréée
            // (aucun échec n'était encore enregistré : la route « échec » n'existait pas).
            migrationBuilder.DropColumn(
                name: "failure_reason",
                table: "deliveries");

            migrationBuilder.AddColumn<int>(
                name: "failure_reason",
                table: "deliveries",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "failed_at",
                table: "deliveries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "id_document",
                table: "deliveries",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "customer_reports",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    type = table.Column<int>(type: "integer", nullable: false),
                    comment = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    is_handled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_reports", x => x.id);
                    table.ForeignKey(
                        name: "fk_customer_reports_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_customer_reports_users_client_id",
                        column: x => x.client_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customer_reports_client_id",
                table: "customer_reports",
                column: "client_id");

            migrationBuilder.CreateIndex(
                name: "ix_customer_reports_order_id",
                table: "customer_reports",
                column: "order_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_reports");

            migrationBuilder.DropColumn(
                name: "failed_at",
                table: "deliveries");

            migrationBuilder.DropColumn(
                name: "id_document",
                table: "deliveries");

            migrationBuilder.DropColumn(
                name: "failure_reason",
                table: "deliveries");

            migrationBuilder.AddColumn<string>(
                name: "failure_reason",
                table: "deliveries",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }
    }
}

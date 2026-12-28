using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLivraison : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "deliveries",
                columns: table => new
                {
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    driver_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    driver_earning = table.Column<decimal>(type: "numeric(10,0)", precision: 10, scale: 0, nullable: false),
                    cash_to_collect = table.Column<decimal>(type: "numeric(10,0)", precision: 10, scale: 0, nullable: true),
                    cash_collected = table.Column<bool>(type: "boolean", nullable: false),
                    age_verified = table.Column<bool>(type: "boolean", nullable: false),
                    failure_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    accepted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    picked_up_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deliveries", x => new { x.order_id, x.driver_id });
                    table.ForeignKey(
                        name: "fk_deliveries_drivers_driver_id",
                        column: x => x.driver_id,
                        principalTable: "drivers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_deliveries_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Livreurs déjà liés à une commande (ancienne colonne orders.driver_id) : une livraison chacun, avant de retirer la colonne.
            migrationBuilder.Sql("""
                INSERT INTO deliveries (order_id, driver_id, status, driver_earning, cash_to_collect, cash_collected, age_verified,
                                        accepted_at, picked_up_at, delivered_at, created_at, updated_at)
                SELECT id, driver_id,
                       CASE status WHEN 6 THEN 5 WHEN 13 THEN 6 WHEN 5 THEN 3 WHEN 11 THEN 7 WHEN 12 THEN 7 ELSE 1 END,
                       delivery_fee,
                       CASE WHEN payment_method = 3 THEN total ELSE NULL END,
                       CASE WHEN status = 6 AND payment_method = 3 THEN TRUE ELSE FALSE END,
                       FALSE,
                       COALESCE(driver_accepted_at, updated_at), NULL, delivered_at, created_at, updated_at
                FROM orders
                WHERE driver_id IS NOT NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_orders_drivers_driver_id",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "ix_orders_driver_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "driver_id",
                table: "orders");

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_driver_id_status",
                table: "deliveries",
                columns: new[] { "driver_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_order_in_progress",
                table: "deliveries",
                column: "order_id",
                unique: true,
                filter: "status < 5");

            migrationBuilder.CreateIndex(
                name: "ix_deliveries_status",
                table: "deliveries",
                column: "status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "deliveries");

            migrationBuilder.AddColumn<Guid>(
                name: "driver_id",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_orders_driver_id",
                table: "orders",
                column: "driver_id");

            migrationBuilder.AddForeignKey(
                name: "fk_orders_drivers_driver_id",
                table: "orders",
                column: "driver_id",
                principalTable: "drivers",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}

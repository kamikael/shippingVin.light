using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations
{
    /// <inheritdoc />
    public partial class CommandeEnTeteEtLignes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_orders_products_product_id",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "ix_orders_product_id",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "ix_orders_reference_product_id",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_amounts",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_quantity_positive",
                table: "orders");

            migrationBuilder.AddColumn<Guid>(
                name: "driver_id",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "subtotal",
                table: "orders",
                type: "numeric(10,0)",
                precision: 10,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "store_id",
                table: "orders",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "order_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(10,0)", precision: 10, scale: 0, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    line_total = table.Column<decimal>(type: "numeric(10,0)", precision: 10, scale: 0, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_lines", x => x.id);
                    table.CheckConstraint("ck_order_lines_amounts", "unit_price > 0 AND line_total > 0");
                    table.CheckConstraint("ck_order_lines_quantity_positive", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_order_lines_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_order_lines_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Conversion des commandes existantes : une ligne « orders » par produit (même référence) devient
            // un en-tête (la première ligne de chaque référence) + ses lignes « order_lines ».
            migrationBuilder.Sql("""
                INSERT INTO order_lines (id, order_id, product_id, product_name, unit_price, quantity, line_total, created_at, updated_at)
                SELECT o.id,
                       (SELECT h.id FROM orders h WHERE h.reference = o.reference ORDER BY h.id LIMIT 1),
                       o.product_id, o.product_name, o.unit_price, o.quantity, o.total, o.created_at, o.updated_at
                FROM orders o;
                """);
            migrationBuilder.Sql("UPDATE orders SET store_id = (SELECT p.store_id FROM products p WHERE p.id = orders.product_id);");
            migrationBuilder.Sql("UPDATE orders SET subtotal = (SELECT SUM(o2.total) FROM orders o2 WHERE o2.reference = orders.reference);");
            migrationBuilder.Sql("UPDATE orders SET total = subtotal + delivery_fee, commission_amount = ROUND(subtotal * commission_percent / 100, 0);");
            migrationBuilder.Sql("DELETE FROM orders WHERE id <> (SELECT h.id FROM orders h WHERE h.reference = orders.reference ORDER BY h.id LIMIT 1);");

            migrationBuilder.DropColumn(
                name: "product_name",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "quantity",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "unit_price",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "product_id",
                table: "orders");

            migrationBuilder.CreateIndex(
                name: "ix_orders_driver_id",
                table: "orders",
                column: "driver_id");

            migrationBuilder.CreateIndex(
                name: "ix_orders_reference",
                table: "orders",
                column: "reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_orders_store_id_status",
                table: "orders",
                columns: new[] { "store_id", "status" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_amounts",
                table: "orders",
                sql: "subtotal > 0 AND total > 0 AND delivery_fee >= 0 AND commission_amount >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_order_lines_order_id_product_id",
                table: "order_lines",
                columns: new[] { "order_id", "product_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_order_lines_product_id",
                table: "order_lines",
                column: "product_id");

            migrationBuilder.AddForeignKey(
                name: "fk_orders_stores_store_id",
                table: "orders",
                column: "store_id",
                principalTable: "stores",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_orders_users_driver_id",
                table: "orders",
                column: "driver_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_orders_stores_store_id",
                table: "orders");

            migrationBuilder.DropForeignKey(
                name: "fk_orders_users_driver_id",
                table: "orders");

            migrationBuilder.DropTable(
                name: "order_lines");

            migrationBuilder.DropIndex(
                name: "ix_orders_driver_id",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "ix_orders_reference",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "ix_orders_store_id_status",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_amounts",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "driver_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "subtotal",
                table: "orders");

            migrationBuilder.RenameColumn(
                name: "store_id",
                table: "orders",
                newName: "product_id");

            migrationBuilder.AddColumn<string>(
                name: "product_name",
                table: "orders",
                type: "character varying(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "quantity",
                table: "orders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "unit_price",
                table: "orders",
                type: "numeric(10,0)",
                precision: 10,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateIndex(
                name: "ix_orders_product_id",
                table: "orders",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_orders_reference_product_id",
                table: "orders",
                columns: new[] { "reference", "product_id" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_amounts",
                table: "orders",
                sql: "unit_price > 0 AND total > 0 AND delivery_fee >= 0 AND commission_amount >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_quantity_positive",
                table: "orders",
                sql: "quantity > 0");

            migrationBuilder.AddForeignKey(
                name: "fk_orders_products_product_id",
                table: "orders",
                column: "product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}

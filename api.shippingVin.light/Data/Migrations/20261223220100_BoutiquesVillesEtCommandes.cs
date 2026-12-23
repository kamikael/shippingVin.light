using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations
{
    /// <inheritdoc />
    public partial class BoutiquesVillesEtCommandes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Villes actuelles des magasins, gardées de côté avant la suppression de stores.city_id.
            migrationBuilder.Sql("CREATE TABLE tmp_store_city AS SELECT id AS store_id, city_id FROM stores;");

            // Commandes de test de l'ancien modèle (commande + lignes + historique) : supprimées, elles ne se convertissent
            // pas en « une ligne par produit ». Le stock encore réservé par les commandes non terminées est rendu.
            migrationBuilder.Sql(
                "UPDATE products SET stock = stock + (SELECT COALESCE(SUM(l.quantity), 0) FROM order_lines l " +
                "JOIN orders o ON o.id = l.order_id WHERE l.product_id = products.id AND o.status IN (1, 2, 3, 4, 5, 7));");
            migrationBuilder.Sql("DELETE FROM order_status_history;");
            migrationBuilder.Sql("DELETE FROM order_lines;");
            migrationBuilder.Sql("DELETE FROM orders;");

            migrationBuilder.DropForeignKey(
                name: "fk_orders_stores_store_id",
                table: "orders");

            migrationBuilder.DropForeignKey(
                name: "fk_stores_cities_city_id",
                table: "stores");

            migrationBuilder.DropTable(
                name: "order_lines");

            migrationBuilder.DropTable(
                name: "order_status_history");

            migrationBuilder.DropIndex(
                name: "ix_stores_city_id_status",
                table: "stores");

            migrationBuilder.DropIndex(
                name: "ix_orders_reference",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "ix_orders_store_id_status",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_amounts_not_negative",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "city_id",
                table: "stores");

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
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "store_cities",
                columns: table => new
                {
                    store_id = table.Column<Guid>(type: "uuid", nullable: false),
                    city_id = table.Column<Guid>(type: "uuid", nullable: false)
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

            // Villes des magasins existants, recopiées dans la nouvelle table d'association.
            migrationBuilder.Sql("INSERT INTO store_cities (store_id, city_id) SELECT store_id, city_id FROM tmp_store_city;");
            migrationBuilder.Sql("DROP TABLE tmp_store_city;");

            migrationBuilder.CreateIndex(
                name: "ix_stores_status",
                table: "stores",
                column: "status");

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

            migrationBuilder.CreateIndex(
                name: "ix_store_cities_city_id",
                table: "store_cities",
                column: "city_id");

            migrationBuilder.AddForeignKey(
                name: "fk_orders_products_product_id",
                table: "orders",
                column: "product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_orders_products_product_id",
                table: "orders");

            migrationBuilder.DropTable(
                name: "store_cities");

            migrationBuilder.DropIndex(
                name: "ix_stores_status",
                table: "stores");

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

            migrationBuilder.DropColumn(
                name: "product_name",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "quantity",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "unit_price",
                table: "orders");

            migrationBuilder.RenameColumn(
                name: "product_id",
                table: "orders",
                newName: "store_id");

            migrationBuilder.AddColumn<Guid>(
                name: "city_id",
                table: "stores",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<decimal>(
                name: "subtotal",
                table: "orders",
                type: "numeric(10,0)",
                precision: 10,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "order_lines",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    line_total = table.Column<decimal>(type: "numeric(10,0)", precision: 10, nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(10,0)", precision: 10, nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_lines", x => x.id);
                    table.CheckConstraint("ck_order_lines_amounts_positive", "unit_price > 0 AND line_total > 0");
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

            migrationBuilder.CreateTable(
                name: "order_status_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    from_status = table.Column<int>(type: "integer", nullable: true),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    to_status = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_status_history", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_status_history_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_order_status_history_users_by_user_id",
                        column: x => x.by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_stores_city_id_status",
                table: "stores",
                columns: new[] { "city_id", "status" });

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
                name: "ck_orders_amounts_not_negative",
                table: "orders",
                sql: "subtotal >= 0 AND delivery_fee >= 0 AND total >= 0 AND commission_amount >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_order_lines_order_id",
                table: "order_lines",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_lines_product_id",
                table: "order_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_status_history_by_user_id",
                table: "order_status_history",
                column: "by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_order_status_history_order_id_at",
                table: "order_status_history",
                columns: new[] { "order_id", "at" });

            migrationBuilder.AddForeignKey(
                name: "fk_orders_stores_store_id",
                table: "orders",
                column: "store_id",
                principalTable: "stores",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_stores_cities_city_id",
                table: "stores",
                column: "city_id",
                principalTable: "cities",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}

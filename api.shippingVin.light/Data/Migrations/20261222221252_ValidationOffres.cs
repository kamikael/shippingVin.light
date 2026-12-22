using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace api.shippingVin.light.Data.Migrations
{
    /// <inheritdoc />
    public partial class ValidationOffres : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "rejection_reason",
                table: "store_offers",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "reviewed_at",
                table: "store_offers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reviewed_by_id",
                table: "store_offers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "status",
                table: "store_offers",
                type: "integer",
                nullable: false,
                defaultValue: 1); // offres déjà envoyées : en attente de validation (OfferStatus.Pending)

            migrationBuilder.AddColumn<DateTime>(
                name: "submitted_at",
                table: "store_offers",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            // Offres envoyées avant la validation : date d'envoi = dernière modification.
            migrationBuilder.Sql("UPDATE store_offers SET submitted_at = updated_at;");

            migrationBuilder.CreateIndex(
                name: "ix_store_offers_reviewed_by_id",
                table: "store_offers",
                column: "reviewed_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_store_offers_status",
                table: "store_offers",
                column: "status");

            migrationBuilder.AddForeignKey(
                name: "fk_store_offers_users_reviewed_by_id",
                table: "store_offers",
                column: "reviewed_by_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_store_offers_users_reviewed_by_id",
                table: "store_offers");

            migrationBuilder.DropIndex(
                name: "ix_store_offers_reviewed_by_id",
                table: "store_offers");

            migrationBuilder.DropIndex(
                name: "ix_store_offers_status",
                table: "store_offers");

            migrationBuilder.DropColumn(
                name: "rejection_reason",
                table: "store_offers");

            migrationBuilder.DropColumn(
                name: "reviewed_at",
                table: "store_offers");

            migrationBuilder.DropColumn(
                name: "reviewed_by_id",
                table: "store_offers");

            migrationBuilder.DropColumn(
                name: "status",
                table: "store_offers");

            migrationBuilder.DropColumn(
                name: "submitted_at",
                table: "store_offers");
        }
    }
}

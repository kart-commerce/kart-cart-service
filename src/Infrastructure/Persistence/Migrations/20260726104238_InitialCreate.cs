using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kart.Cart.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pgcrypto", ",,");

            migrationBuilder.CreateTable(
                name: "carts",
                columns: table => new
                {
                    cart_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    guest_session_id = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    updated_by = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_carts", x => x.cart_id);
                    table.CheckConstraint("ck_carts_owner_exclusive", "(user_id IS NOT NULL AND guest_session_id IS NULL) OR (user_id IS NULL AND guest_session_id IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "cart_line_items",
                columns: table => new
                {
                    line_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cart_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku = table.Column<string>(type: "text", nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    availability = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    updated_by = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cart_line_items", x => x.line_item_id);
                    table.ForeignKey(
                        name: "FK_cart_line_items_carts_cart_id",
                        column: x => x.cart_id,
                        principalTable: "carts",
                        principalColumn: "cart_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cart_outbox_events",
                columns: table => new
                {
                    outbox_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cart_id = table.Column<Guid>(type: "uuid", nullable: false),
                    projected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "text", nullable: false),
                    aggregate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "text", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cart_outbox_events", x => x.outbox_id);
                    table.CheckConstraint("ck_cart_outbox_events_event_type", "event_type IN ('CartCheckedOut', 'CartMutated')");
                    table.ForeignKey(
                        name: "FK_cart_outbox_events_carts_cart_id",
                        column: x => x.cart_id,
                        principalTable: "carts",
                        principalColumn: "cart_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "idx_cart_line_items_cart",
                table: "cart_line_items",
                column: "cart_id");

            migrationBuilder.CreateIndex(
                name: "idx_cart_line_items_sku",
                table: "cart_line_items",
                column: "sku");

            migrationBuilder.CreateIndex(
                name: "uq_cart_line_items_cart_sku",
                table: "cart_line_items",
                columns: new[] { "cart_id", "sku" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_cart_outbox_unprojected",
                table: "cart_outbox_events",
                column: "outbox_id",
                filter: "projected_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "idx_cart_outbox_unpublished",
                table: "cart_outbox_events",
                column: "outbox_id",
                filter: "published_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_cart_outbox_events_cart_id",
                table: "cart_outbox_events",
                column: "cart_id");

            migrationBuilder.CreateIndex(
                name: "idx_carts_active_updated_at",
                table: "carts",
                column: "updated_at",
                filter: "status = 'active'");

            migrationBuilder.CreateIndex(
                name: "idx_carts_user_id",
                table: "carts",
                column: "user_id",
                filter: "user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "uq_carts_guest_active",
                table: "carts",
                column: "guest_session_id",
                unique: true,
                filter: "status = 'active' AND guest_session_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "uq_carts_user_active",
                table: "carts",
                column: "user_id",
                unique: true,
                filter: "status = 'active' AND user_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cart_line_items");

            migrationBuilder.DropTable(
                name: "cart_outbox_events");

            migrationBuilder.DropTable(
                name: "carts");
        }
    }
}

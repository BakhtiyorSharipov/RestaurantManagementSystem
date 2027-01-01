using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RestaurantManagementSystem.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddConcurrencyAndReportIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The row versions map to PostgreSQL's built-in xmin system column, so no column is added.
            // Each order already has exactly one payment, so the unique index applies to existing data.
            migrationBuilder.DropIndex(
                name: "IX_payments_OrderId",
                table: "payments");



            migrationBuilder.CreateIndex(
                name: "IX_payments_OrderId",
                table: "payments",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_orders_CancelledAtUtc",
                table: "orders",
                column: "CancelledAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_orders_CompletedAtUtc",
                table: "orders",
                column: "CompletedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_OrderId",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_orders_CancelledAtUtc",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "IX_orders_CompletedAtUtc",
                table: "orders");



            migrationBuilder.CreateIndex(
                name: "IX_payments_OrderId",
                table: "payments",
                column: "OrderId");
        }
    }
}

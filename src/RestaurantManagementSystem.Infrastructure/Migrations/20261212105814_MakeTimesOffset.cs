using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RestaurantManagementSystem.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MakeTimesOffset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "UpdatedAt",
                table: "products",
                newName: "UpdatedAtUtc");

            migrationBuilder.RenameColumn(
                name: "CreatedAt",
                table: "products",
                newName: "CreatedAtUtc");

            migrationBuilder.RenameColumn(
                name: "CreatedAt",
                table: "payments",
                newName: "CreatedAtUtc");

            migrationBuilder.RenameColumn(
                name: "ConfirmedAt",
                table: "payments",
                newName: "ConfirmedAtUtc");

            migrationBuilder.RenameColumn(
                name: "PaidAt",
                table: "orders",
                newName: "PaidAtUtc");

            migrationBuilder.RenameColumn(
                name: "CreatedAt",
                table: "orders",
                newName: "CreatedAtUtc");

            migrationBuilder.RenameColumn(
                name: "CompletedAt",
                table: "orders",
                newName: "CompletedAtUtc");

            migrationBuilder.RenameColumn(
                name: "CancelledAt",
                table: "orders",
                newName: "CancelledAtUtc");

            migrationBuilder.RenameIndex(
                name: "IX_orders_CreatedAt",
                table: "orders",
                newName: "IX_orders_CreatedAtUtc");

            migrationBuilder.RenameColumn(
                name: "CreatedAt",
                table: "expenses",
                newName: "CreatedAtUtc");

            migrationBuilder.RenameIndex(
                name: "IX_expenses_CreatedAt",
                table: "expenses",
                newName: "IX_expenses_CreatedAtUtc");

            migrationBuilder.RenameColumn(
                name: "CreatedAt",
                table: "employees",
                newName: "CreatedAtUtc");

            migrationBuilder.RenameColumn(
                name: "CreatedAt",
                table: "categories",
                newName: "CreatedAtUtc");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "expense_categories",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "expense_categories");

            migrationBuilder.RenameColumn(
                name: "UpdatedAtUtc",
                table: "products",
                newName: "UpdatedAt");

            migrationBuilder.RenameColumn(
                name: "CreatedAtUtc",
                table: "products",
                newName: "CreatedAt");

            migrationBuilder.RenameColumn(
                name: "CreatedAtUtc",
                table: "payments",
                newName: "CreatedAt");

            migrationBuilder.RenameColumn(
                name: "ConfirmedAtUtc",
                table: "payments",
                newName: "ConfirmedAt");

            migrationBuilder.RenameColumn(
                name: "PaidAtUtc",
                table: "orders",
                newName: "PaidAt");

            migrationBuilder.RenameColumn(
                name: "CreatedAtUtc",
                table: "orders",
                newName: "CreatedAt");

            migrationBuilder.RenameColumn(
                name: "CompletedAtUtc",
                table: "orders",
                newName: "CompletedAt");

            migrationBuilder.RenameColumn(
                name: "CancelledAtUtc",
                table: "orders",
                newName: "CancelledAt");

            migrationBuilder.RenameIndex(
                name: "IX_orders_CreatedAtUtc",
                table: "orders",
                newName: "IX_orders_CreatedAt");

            migrationBuilder.RenameColumn(
                name: "CreatedAtUtc",
                table: "expenses",
                newName: "CreatedAt");

            migrationBuilder.RenameIndex(
                name: "IX_expenses_CreatedAtUtc",
                table: "expenses",
                newName: "IX_expenses_CreatedAt");

            migrationBuilder.RenameColumn(
                name: "CreatedAtUtc",
                table: "employees",
                newName: "CreatedAt");

            migrationBuilder.RenameColumn(
                name: "CreatedAtUtc",
                table: "categories",
                newName: "CreatedAt");
        }
    }
}

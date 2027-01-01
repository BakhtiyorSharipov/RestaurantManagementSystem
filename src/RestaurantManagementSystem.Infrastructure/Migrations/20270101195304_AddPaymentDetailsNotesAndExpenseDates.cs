using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RestaurantManagementSystem.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentDetailsNotesAndExpenseDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NonCashProviders",
                table: "restaurant_settings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AmountReceived",
                table: "payments",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ChangeGiven",
                table: "payments",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "payments",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TableNumber",
                table: "orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "order_items",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAtUtc",
                table: "expenses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DeletedBy",
                table: "expenses",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SpentAtUtc",
                table: "expenses",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAtUtc",
                table: "expenses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedBy",
                table: "expenses",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_expenses_SpentAtUtc",
                table: "expenses",
                column: "SpentAtUtc");
        
            // Expenses entered before this release were spent when they were entered.
            migrationBuilder.Sql("UPDATE expenses SET \"SpentAtUtc\" = \"CreatedAtUtc\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_expenses_SpentAtUtc",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "NonCashProviders",
                table: "restaurant_settings");

            migrationBuilder.DropColumn(
                name: "AmountReceived",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "ChangeGiven",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "Provider",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "TableNumber",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "order_items");

            migrationBuilder.DropColumn(
                name: "DeletedAtUtc",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "DeletedBy",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "SpentAtUtc",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "UpdatedBy",
                table: "expenses");
        }
    }
}

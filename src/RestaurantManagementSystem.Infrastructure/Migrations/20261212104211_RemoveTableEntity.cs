using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RestaurantManagementSystem.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RemoveTableEntity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_orders_restaurant_tables_TableId",
                table: "orders");

            migrationBuilder.DropForeignKey(
                name: "FK_orders_restaurant_tables_TableId1",
                table: "orders");

            migrationBuilder.DropTable(
                name: "restaurant_tables");

            migrationBuilder.DropIndex(
                name: "IX_orders_TableId",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "IX_orders_TableId1",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "TableId",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "TableId1",
                table: "orders");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "TableId",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TableId1",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "restaurant_tables",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    TableNumber = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_restaurant_tables", x => x.Id);
                    table.CheckConstraint("ck_restaurant_tables_table_number", "\"TableNumber\" > 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_orders_TableId",
                table: "orders",
                column: "TableId");

            migrationBuilder.CreateIndex(
                name: "IX_orders_TableId1",
                table: "orders",
                column: "TableId1");

            migrationBuilder.CreateIndex(
                name: "IX_restaurant_tables_TableNumber",
                table: "restaurant_tables",
                column: "TableNumber",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_orders_restaurant_tables_TableId",
                table: "orders",
                column: "TableId",
                principalTable: "restaurant_tables",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_orders_restaurant_tables_TableId1",
                table: "orders",
                column: "TableId1",
                principalTable: "restaurant_tables",
                principalColumn: "Id");
        }
    }
}

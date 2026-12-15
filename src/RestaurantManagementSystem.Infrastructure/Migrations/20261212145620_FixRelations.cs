using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RestaurantManagementSystem.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FixRelations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_expenses_expense_categories_CategoryEntityId",
                table: "expenses");

            migrationBuilder.DropForeignKey(
                name: "FK_products_categories_CategoryEntityId",
                table: "products");

            migrationBuilder.DropIndex(
                name: "IX_products_CategoryEntityId",
                table: "products");

            migrationBuilder.DropIndex(
                name: "IX_expenses_CategoryEntityId",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "CategoryEntityId",
                table: "products");

            migrationBuilder.DropColumn(
                name: "CategoryEntityId",
                table: "expenses");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CategoryEntityId",
                table: "products",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "CategoryEntityId",
                table: "expenses",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_products_CategoryEntityId",
                table: "products",
                column: "CategoryEntityId");

            migrationBuilder.CreateIndex(
                name: "IX_expenses_CategoryEntityId",
                table: "expenses",
                column: "CategoryEntityId");

            migrationBuilder.AddForeignKey(
                name: "FK_expenses_expense_categories_CategoryEntityId",
                table: "expenses",
                column: "CategoryEntityId",
                principalTable: "expense_categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_products_categories_CategoryEntityId",
                table: "products",
                column: "CategoryEntityId",
                principalTable: "categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}

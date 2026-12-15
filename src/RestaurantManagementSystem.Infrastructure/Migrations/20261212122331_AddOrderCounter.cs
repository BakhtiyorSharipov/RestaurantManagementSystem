
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RestaurantManagementSystem.Infrastructure.Migrations;

public partial class AddOrderCounter : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_order_items_orders_OrderEntityId",
            table: "order_items");

        migrationBuilder.DropForeignKey(
            name: "FK_order_items_products_ProductEntityId",
            table: "order_items");

        migrationBuilder.DropForeignKey(
            name: "FK_payments_orders_OrderEntityId",
            table: "payments");

        migrationBuilder.DropIndex(
            name: "IX_payments_OrderEntityId",
            table: "payments");

        migrationBuilder.DropIndex(
            name: "IX_order_items_OrderEntityId",
            table: "order_items");

        migrationBuilder.DropIndex(
            name: "IX_order_items_ProductEntityId",
            table: "order_items");

        migrationBuilder.DropIndex(
            name: "IX_orders_OrderNumber",
            table: "orders");

        migrationBuilder.DropColumn(
            name: "OrderEntityId",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "OrderEntityId",
            table: "order_items");

        migrationBuilder.DropColumn(
            name: "ProductEntityId",
            table: "order_items");

        migrationBuilder.DropColumn(
            name: "OrderNumber",
            table: "orders");

        migrationBuilder.AlterColumn<int>(
            name: "Method",
            table: "payments",
            type: "integer",
            nullable: true,
            oldClrType: typeof(int),
            oldType: "integer");

        migrationBuilder.AddColumn<DateOnly>(
            name: "BusinessDate",
            table: "orders",
            type: "date",
            nullable: false,
            defaultValue: new DateOnly(1, 1, 1));

        migrationBuilder.AddColumn<int>(
            name: "DailyOrderNumber",
            table: "orders",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "order_number_counters",
            columns: table => new
            {
                BusinessDate = table.Column<DateOnly>(
                    type: "date",
                    nullable: false),

                LastNumber = table.Column<int>(
                    type: "integer",
                    nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey(
                    "PK_order_number_counters",
                    x => x.BusinessDate);

                table.CheckConstraint(
                    "ck_order_number_counters_last_number",
                    "\"LastNumber\" > 0");
            });

        migrationBuilder.Sql(
            """
            WITH numbered_orders AS
            (
                SELECT
                    "Id",
                    ("CreatedAtUtc" AT TIME ZONE 'Asia/Dushanbe')::date AS business_date,
                    ROW_NUMBER() OVER (
                        PARTITION BY
                            ("CreatedAtUtc" AT TIME ZONE 'Asia/Dushanbe')::date
                        ORDER BY "CreatedAtUtc", "Id"
                    ) AS daily_number
                FROM orders
            )
            UPDATE orders AS o
            SET
                "BusinessDate" = n.business_date,
                "DailyOrderNumber" = n.daily_number
            FROM numbered_orders AS n
            WHERE o."Id" = n."Id";
            """);

        // Initialize counters from existing orders.
        migrationBuilder.Sql(
            """
            INSERT INTO order_number_counters (
                "BusinessDate",
                "LastNumber"
            )
            SELECT
                "BusinessDate",
                MAX("DailyOrderNumber")
            FROM orders
            GROUP BY "BusinessDate";
            """);

        migrationBuilder.CreateIndex(
            name: "IX_orders_BusinessDate_DailyOrderNumber",
            table: "orders",
            columns: new[] { "BusinessDate", "DailyOrderNumber" },
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_orders_daily_order_number",
            table: "orders",
            sql: "\"DailyOrderNumber\" > 0");

        migrationBuilder.AddCheckConstraint(
            name: "ck_orders_total_amount",
            table: "orders",
            sql: "\"TotalAmount\" >= 0");

        migrationBuilder.AddCheckConstraint(
            name: "ck_order_items_line_total",
            table: "order_items",
            sql: "\"LineTotal\" >= 0");

        migrationBuilder.Sql(
            """
            CREATE OR REPLACE FUNCTION generate_daily_order_number(
                p_business_date DATE
            )
            RETURNS INTEGER
            LANGUAGE SQL
            AS $$
                INSERT INTO order_number_counters (
                    "BusinessDate",
                    "LastNumber"
                )
                VALUES (
                    p_business_date,
                    1
                )
                ON CONFLICT ("BusinessDate")
                DO UPDATE
                SET "LastNumber" =
                    order_number_counters."LastNumber" + 1
                RETURNING "LastNumber";
            $$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP FUNCTION IF EXISTS generate_daily_order_number(DATE);
            """);

        migrationBuilder.DropCheckConstraint(
            name: "ck_orders_daily_order_number",
            table: "orders");

        migrationBuilder.DropCheckConstraint(
            name: "ck_orders_total_amount",
            table: "orders");

        migrationBuilder.DropCheckConstraint(
            name: "ck_order_items_line_total",
            table: "order_items");

        migrationBuilder.DropIndex(
            name: "IX_orders_BusinessDate_DailyOrderNumber",
            table: "orders");

        migrationBuilder.DropTable(
            name: "order_number_counters");

        migrationBuilder.DropColumn(
            name: "BusinessDate",
            table: "orders");

        migrationBuilder.DropColumn(
            name: "DailyOrderNumber",
            table: "orders");

        migrationBuilder.AlterColumn<int>(
            name: "Method",
            table: "payments",
            type: "integer",
            nullable: false,
            defaultValue: 0,
            oldClrType: typeof(int),
            oldType: "integer",
            oldNullable: true);

        migrationBuilder.AddColumn<string>(
            name: "OrderNumber",
            table: "orders",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateIndex(
            name: "IX_orders_OrderNumber",
            table: "orders",
            column: "OrderNumber",
            unique: true);

        migrationBuilder.AddColumn<Guid>(
            name: "OrderEntityId",
            table: "payments",
            type: "uuid",
            nullable: false,
            defaultValue: Guid.Empty);

        migrationBuilder.AddColumn<Guid>(
            name: "OrderEntityId",
            table: "order_items",
            type: "uuid",
            nullable: false,
            defaultValue: Guid.Empty);

        migrationBuilder.AddColumn<Guid>(
            name: "ProductEntityId",
            table: "order_items",
            type: "uuid",
            nullable: false,
            defaultValue: Guid.Empty);

        migrationBuilder.CreateIndex(
            name: "IX_payments_OrderEntityId",
            table: "payments",
            column: "OrderEntityId");

        migrationBuilder.CreateIndex(
            name: "IX_order_items_OrderEntityId",
            table: "order_items",
            column: "OrderEntityId");

        migrationBuilder.CreateIndex(
            name: "IX_order_items_ProductEntityId",
            table: "order_items",
            column: "ProductEntityId");
    }
}

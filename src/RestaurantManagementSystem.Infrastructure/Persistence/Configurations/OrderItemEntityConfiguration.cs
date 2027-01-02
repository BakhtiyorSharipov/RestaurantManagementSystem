using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class OrderItemEntityConfiguration
    : IEntityTypeConfiguration<OrderItemEntity>
{
    public void Configure(EntityTypeBuilder<OrderItemEntity> builder)
    {
        builder.ToTable("order_items");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ProductName)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(x => x.UnitPrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.UnitCost)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.LineTotal)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.Quantity)
            .HasPrecision(18, 3)
            .IsRequired();

        // Existing rows become Piece (0) when the column is added.
        builder.Property(x => x.Unit)
            .IsRequired();

        builder.Property(x => x.Note)
            .HasMaxLength(200);

        builder.Property(x => x.SendToKitchen)
            .IsRequired();

        builder.HasOne<OrderEntity>()
            .WithMany()
            .HasForeignKey(x => x.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ProductEntity>()
            .WithMany()
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.OrderId);

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_order_items_quantity",
                "\"Quantity\" > 0");

            table.HasCheckConstraint(
                "ck_order_items_unit_price",
                "\"UnitPrice\" >= 0");

            table.HasCheckConstraint(
                "ck_order_items_unit_cost",
                "\"UnitCost\" >= 0");

            table.HasCheckConstraint(
                "ck_order_items_line_total",
                "\"LineTotal\" >= 0");
        });
    }
}
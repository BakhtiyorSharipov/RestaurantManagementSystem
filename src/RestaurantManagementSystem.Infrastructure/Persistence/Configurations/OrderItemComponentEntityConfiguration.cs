using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class OrderItemComponentEntityConfiguration
    : IEntityTypeConfiguration<OrderItemComponentEntity>
{
    public void Configure(EntityTypeBuilder<OrderItemComponentEntity> builder)
    {
        builder.ToTable("order_item_components");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ProductName)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(x => x.GroupName)
            .HasMaxLength(100);

        builder.Property(x => x.Quantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(x => x.UnitCost)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.ExtraPrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.HasOne(x => x.OrderItemEntity)
            .WithMany(x => x.Components)
            .HasForeignKey(x => x.OrderItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ProductEntity>()
            .WithMany()
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.OrderItemId);
        builder.HasIndex(x => x.ProductId);

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_order_item_components_quantity",
                "\"Quantity\" > 0");
        });
    }
}

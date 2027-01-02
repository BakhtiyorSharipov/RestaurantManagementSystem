using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class RegularOrderEntityConfiguration : IEntityTypeConfiguration<RegularOrderEntity>
{
    public void Configure(EntityTypeBuilder<RegularOrderEntity> builder)
    {
        builder.ToTable("regular_orders");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).IsRequired().HasMaxLength(100);
        builder.Property(x => x.Note).HasMaxLength(200);

        builder.HasOne(x => x.CustomerEntity)
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.CustomerId);

        builder.ToTable(table => table.HasCheckConstraint(
            "ck_regular_orders_days", "\"DaysOfWeek\" BETWEEN 1 AND 127"));
    }
}

public class RegularOrderItemEntityConfiguration : IEntityTypeConfiguration<RegularOrderItemEntity>
{
    public void Configure(EntityTypeBuilder<RegularOrderItemEntity> builder)
    {
        builder.ToTable("regular_order_items");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Quantity).HasPrecision(18, 3);

        builder.HasOne<RegularOrderEntity>()
            .WithMany(x => x.Items)
            .HasForeignKey(x => x.RegularOrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.ProductEntity)
            .WithMany()
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.RegularOrderId);
        builder.HasIndex(x => x.ProductId);

        builder.ToTable(table => table.HasCheckConstraint("ck_regular_order_items_quantity", "\"Quantity\" > 0"));
    }
}

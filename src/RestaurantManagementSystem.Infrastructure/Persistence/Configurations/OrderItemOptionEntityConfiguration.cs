using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class OrderItemOptionEntityConfiguration
    : IEntityTypeConfiguration<OrderItemOptionEntity>
{
    public void Configure(EntityTypeBuilder<OrderItemOptionEntity> builder)
    {
        builder.ToTable("order_item_options");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.OptionName)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(x => x.Type)
            .IsRequired();

        builder.Property(x => x.AdditionalPrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.HasOne(x => x.OrderItemEntity)
            .WithMany(x => x.Options)
            .HasForeignKey(x => x.OrderItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.OrderItemId);

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_order_item_options_additional_price",
                "\"AdditionalPrice\" >= 0");
        });
    }
}
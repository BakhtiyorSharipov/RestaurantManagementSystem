using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class ComboComponentEntityConfiguration
    : IEntityTypeConfiguration<ComboComponentEntity>
{
    public void Configure(EntityTypeBuilder<ComboComponentEntity> builder)
    {
        builder.ToTable("combo_components");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Quantity)
            .HasPrecision(18, 3)
            .IsRequired();

        builder.Property(x => x.ExtraPrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.HasOne<ProductEntity>()
            .WithMany(x => x.ComboComponents)
            .HasForeignKey(x => x.ComboProductId)
            .OnDelete(DeleteBehavior.Cascade);

        // A product used inside a combo cannot be deleted from under it.
        builder.HasOne(x => x.ProductEntity)
            .WithMany()
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Group)
            .WithMany(x => x.Components)
            .HasForeignKey(x => x.GroupId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.ComboProductId);
        builder.HasIndex(x => x.ProductId);
        builder.HasIndex(x => x.GroupId);

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_combo_components_quantity",
                "\"Quantity\" > 0");

            table.HasCheckConstraint(
                "ck_combo_components_extra_price",
                "\"ExtraPrice\" >= 0");
        });
    }
}

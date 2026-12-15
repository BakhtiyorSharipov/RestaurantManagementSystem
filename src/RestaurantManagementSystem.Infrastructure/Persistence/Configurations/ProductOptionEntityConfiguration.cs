using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class ProductOptionEntityConfiguration
    : IEntityTypeConfiguration<ProductOptionEntity>
{
    public void Configure(EntityTypeBuilder<ProductOptionEntity> builder)
    {
        builder.ToTable("product_options");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(x => x.Type)
            .IsRequired();

        builder.Property(x => x.AdditionalPrice)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.IsActive)
            .IsRequired();

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.HasOne(x => x.ProductEntity)
            .WithMany(x => x.Options)
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.ProductId);

        builder.HasIndex(x => new
        {
            x.ProductId,
            x.Name,
            x.Type
        }).IsUnique();

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_product_options_additional_price",
                "\"AdditionalPrice\" >= 0");
        });
    }
}
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class CustomerPriceEntityConfiguration : IEntityTypeConfiguration<CustomerPriceEntity>
{
    public void Configure(EntityTypeBuilder<CustomerPriceEntity> builder)
    {
        builder.ToTable("customer_prices");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Price).HasPrecision(18, 2);

        builder.HasOne(x => x.CustomerEntity)
            .WithMany(x => x.Prices)
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.ProductEntity)
            .WithMany()
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.CustomerId, x.ProductId }).IsUnique();
        builder.HasIndex(x => x.ProductId);

        builder.ToTable(table => table.HasCheckConstraint("ck_customer_prices_price", "\"Price\" > 0"));
    }
}

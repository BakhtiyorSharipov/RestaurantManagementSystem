using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class CustomerEntityConfiguration : IEntityTypeConfiguration<CustomerEntity>
{
    public void Configure(EntityTypeBuilder<CustomerEntity> builder)
    {
        builder.ToTable("customers");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).IsRequired().HasMaxLength(150);
        builder.Property(x => x.Phone).HasMaxLength(30);
        builder.Property(x => x.PhoneDigits).HasMaxLength(30);
        builder.Property(x => x.Address).HasMaxLength(500);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.CreditLimit).HasPrecision(18, 2);

        // One active customer per phone number, so phone lookup finds exactly one.
        builder.HasIndex(x => x.PhoneDigits)
            .IsUnique()
            .HasFilter("\"PhoneDigits\" IS NOT NULL AND \"IsActive\"");

        builder.HasIndex(x => x.Name);

        builder.ToTable(table => table.HasCheckConstraint(
            "ck_customers_credit_limit", "\"CreditLimit\" IS NULL OR \"CreditLimit\" >= 0"));
    }
}

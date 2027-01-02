using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class CustomerPaymentEntityConfiguration : IEntityTypeConfiguration<CustomerPaymentEntity>
{
    public void Configure(EntityTypeBuilder<CustomerPaymentEntity> builder)
    {
        builder.ToTable("customer_payments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Provider).HasMaxLength(50);
        builder.Property(x => x.Note).HasMaxLength(200);
        builder.Property(x => x.CancellationReason).HasMaxLength(200);

        builder.HasOne<CustomerEntity>()
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.CustomerId);
        builder.HasIndex(x => x.ReceivedAtUtc);

        builder.ToTable(table => table.HasCheckConstraint("ck_customer_payments_amount", "\"Amount\" > 0"));
    }
}

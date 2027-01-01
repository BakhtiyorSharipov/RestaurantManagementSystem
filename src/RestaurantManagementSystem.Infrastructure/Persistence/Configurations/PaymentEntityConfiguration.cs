using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class PaymentEntityConfiguration : IEntityTypeConfiguration<PaymentEntity>
{
    public void Configure(EntityTypeBuilder<PaymentEntity> builder)
    {
        builder.ToTable("payments");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Method)
            .IsRequired(false);

        builder.Property(x => x.Status)
            .IsRequired();

        builder.Property(x => x.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.TransactionReference)
            .HasMaxLength(150);

        builder.Property(x => x.Provider)
            .HasMaxLength(50);

        builder.Property(x => x.AmountReceived)
            .HasPrecision(18, 2);

        builder.Property(x => x.ChangeGiven)
            .HasPrecision(18, 2);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.HasOne<OrderEntity>()
            .WithMany()
            .HasForeignKey(x => x.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<EmployeeEntity>()
            .WithMany()
            .HasForeignKey(x => x.ConfirmedBy)
            .OnDelete(DeleteBehavior.Restrict);

        // Each order has exactly one payment; reports join on it and would double-count otherwise.
        builder.HasIndex(x => x.OrderId)
            .IsUnique();

        builder.Property<uint>("RowVersion")
            .IsRowVersion();

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_payments_amount",
                "\"Amount\" > 0");
        });
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class OrderEntityConfiguration : IEntityTypeConfiguration<OrderEntity>
{
    public void Configure(EntityTypeBuilder<OrderEntity> builder)
    {
        builder.ToTable("orders");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.BusinessDate)
            .IsRequired();

        builder.Property(x => x.DailyOrderNumber)
            .IsRequired();

        builder.Property(x => x.OrderType)
            .IsRequired();

        builder.Property(x => x.Status)
            .IsRequired();

        builder.Property(x => x.TotalAmount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.CustomerName)
            .HasMaxLength(150);

        builder.Property(x => x.CustomerPhone)
            .HasMaxLength(30);

        builder.Property(x => x.DeliveryAddress)
            .HasMaxLength(500);

        builder.Property(x => x.DeliveryInstructions)
            .HasMaxLength(500);

        builder.Property(x => x.CancellationReason)
            .HasMaxLength(500);

        builder.Property(x => x.TableNumber)
            .HasMaxLength(20);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.HasIndex(x => new { x.BusinessDate, x.DailyOrderNumber })
            .IsUnique();

        // One order per till attempt; see CreateOrderRequest.ClientRequestId.
        builder.HasIndex(x => x.ClientRequestId)
            .IsUnique()
            .HasFilter("\"ClientRequestId\" IS NOT NULL");

        builder.HasOne<CustomerEntity>()
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RegularOrderEntity>()
            .WithMany()
            .HasForeignKey(x => x.RegularOrderId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.CustomerId);
        builder.HasIndex(x => new { x.RegularOrderId, x.BusinessDate });

        builder.HasIndex(x => x.CreatedAtUtc);
        builder.HasIndex(x => x.Status);
        // Reports and dashboards filter on these.
        builder.HasIndex(x => x.CompletedAtUtc);
        builder.HasIndex(x => x.CancelledAtUtc);

        // PostgreSQL xmin: a cashier and a cook changing the same order at once get a 409
        // instead of silently overwriting each other's status.
        builder.Property<uint>("RowVersion")
            .IsRowVersion();

        builder.HasOne<EmployeeEntity>()
            .WithMany()
            .HasForeignKey(x => x.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<EmployeeEntity>()
            .WithMany()
            .HasForeignKey(x => x.CancelledBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_orders_daily_order_number",
                "\"DailyOrderNumber\" > 0");

            table.HasCheckConstraint(
                "ck_orders_total_amount",
                "\"TotalAmount\" >= 0");
        });
    }
}

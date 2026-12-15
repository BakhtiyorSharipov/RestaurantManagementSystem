using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class OrderNumberCounterEntityConfiguration
    : IEntityTypeConfiguration<OrderNumberCounterEntity>
{
    public void Configure(EntityTypeBuilder<OrderNumberCounterEntity> builder)
    {
        builder.ToTable("order_number_counters");

        builder.HasKey(x => x.BusinessDate);

        builder.Property(x => x.LastNumber)
            .IsRequired();

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_order_number_counters_last_number",
                "\"LastNumber\" > 0");
        });
    }
}
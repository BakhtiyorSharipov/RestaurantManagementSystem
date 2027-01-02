using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class RestaurantSettingsConfiguration
    : IEntityTypeConfiguration<RestaurantSettingsEntity>
{
    public void Configure(EntityTypeBuilder<RestaurantSettingsEntity> builder)
    {
        builder.ToTable("restaurant_settings");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.RestaurantName)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(x => x.LogoUrl)
            .HasMaxLength(500);

        builder.Property(x => x.PhoneNumber)
            .HasMaxLength(30);

        builder.Property(x => x.Address)
            .HasMaxLength(300);

        builder.Property(x => x.PrimaryColor)
            .IsRequired()
            .HasMaxLength(7);

        builder.Property(x => x.AccentColor)
            .IsRequired()
            .HasMaxLength(7);

        builder.Property(x => x.BackgroundColor)
            .IsRequired()
            .HasMaxLength(7);

        builder.Property(x => x.WeatherLocation)
            .HasMaxLength(150);

        builder.Property(x => x.NonCashProviders)
            .HasMaxLength(500);

        // Existing restaurants get PayLaterEnabled = false and SeparateCustomerSales = true
        // (set in the AddCustomerAccounts migration).

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.UpdatedAtUtc);
    }
}
namespace RestaurantManagementSystem.Domain.Entities;

public class RestaurantSettingsEntity
{
    public Guid Id { get; set; }

    public string RestaurantName { get; set; } = string.Empty;
    public string? LogoUrl { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Address { get; set; }

    public string PrimaryColor { get; set; } = "#171717";
    public string AccentColor { get; set; } = "#FACC15";
    public string BackgroundColor { get; set; } = "#FFFFFF";

    public bool IsClockEnabled { get; set; } = true;
    public bool IsWeatherEnabled { get; set; } = false;
    public string? WeatherLocation { get; set; }
    public string? NonCashProviders { get; set; }
    // Regular customers may take orders now and pay later (each customer must also allow it).
    public bool PayLaterEnabled { get; set; }
    // Reports show sales to regular customers apart from walk-in sales.
    public bool SeparateCustomerSales { get; set; } = true;

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}
namespace RestaurantManagementSystem.Application.Responses.Settings;

public record RestaurantSettingsDto(
    Guid Id,
    string RestaurantName,
    string? LogoUrl,
    string? PhoneNumber,
    string? Address,
    string PrimaryColor,
    string AccentColor,
    bool IsClockEnabled,
    bool IsWeatherEnabled,
    string? WeatherLocation,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    IReadOnlyList<string>? NonCashProviders = null,
    bool PayLaterEnabled = false,
    bool SeparateCustomerSales = true
);
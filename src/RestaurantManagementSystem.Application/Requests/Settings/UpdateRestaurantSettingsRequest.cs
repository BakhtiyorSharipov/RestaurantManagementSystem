using Microsoft.AspNetCore.Http;

namespace RestaurantManagementSystem.Application.Requests.Settings;

public record UpdateRestaurantSettingsRequest(
    string RestaurantName,
    string? PhoneNumber,
    string? Address,
    string PrimaryColor,
    string AccentColor,
    bool IsClockEnabled,
    bool IsWeatherEnabled,
    string? WeatherLocation,
    IFormFile? Image,
    // Comma-separated non-cash providers offered at the till, for example "Alif, DC, Card".
    // Empty means the till shows a single "Non-cash" button.
    string? NonCashProviders = null,
    // Null keeps the current value (older screens do not send these).
    bool? PayLaterEnabled = null,
    bool? SeparateCustomerSales = null
);
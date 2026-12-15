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
    IFormFile? Image
);
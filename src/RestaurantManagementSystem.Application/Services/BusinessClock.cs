namespace RestaurantManagementSystem.Application.Services;

/// <summary>The restaurant's local day. Order numbers, reports and dashboards all use this time zone.</summary>
public static class BusinessClock
{
    // Tajikistan (UTC+5, no daylight saving). The order-number migration uses the same zone.
    public static readonly TimeZoneInfo TimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Asia/Dushanbe");

    public static DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZone).DateTime);
}

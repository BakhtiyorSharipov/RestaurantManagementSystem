namespace RestaurantManagementSystem.Application.Services;

/// <summary>The restaurant's local day. Order numbers, reports and dashboards all use this time zone.</summary>
public static class BusinessClock
{
    // Tajikistan (UTC+5, no daylight saving). The order-number migration uses the same zone.
    public static readonly TimeZoneInfo TimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Asia/Dushanbe");

    public static DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZone).DateTime);

    public static DateOnly DateOf(DateTimeOffset utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, TimeZone).DateTime);

    /// <summary>
    /// The moment to record for something that happened on a business day: now for today,
    /// otherwise midday of that day, which is safely inside it in any report range.
    /// </summary>
    public static DateTimeOffset MomentOn(DateOnly day)
    {
        if (day == Today())
        {
            return DateTimeOffset.UtcNow;
        }

        var local = day.ToDateTime(new TimeOnly(12, 0));
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, TimeZone), TimeSpan.Zero);
    }
}

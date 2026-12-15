using RestaurantManagementSystem.Application.Enums;
using RestaurantManagementSystem.Application.Responses.Dashboard;

namespace RestaurantManagementSystem.Application.Services.Dashboard;

public static class DashboardPeriodCalculator
{
    private static readonly TimeZoneInfo BusinessTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Asia/Dushanbe");

    public static DashboardPeriodRange Calculate(DashboardPeriod period)
    {
        DateTimeOffset businessNow =
            TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, BusinessTimeZone);

        DateOnly today = DateOnly.FromDateTime(businessNow.DateTime);

        DateOnly startDate;
        DateOnly endDate;

        switch (period)
        {
            case DashboardPeriod.Daily:
                startDate = today;
                endDate = today.AddDays(1);
                break;

            case DashboardPeriod.Weekly:
                int daysSinceMonday = ((int)today.DayOfWeek + 6) % 7;

                startDate = today.AddDays(-daysSinceMonday);
                endDate = startDate.AddDays(7);
                break;

            case DashboardPeriod.Monthly:
                startDate = new DateOnly(today.Year, today.Month, 1);
                endDate = startDate.AddMonths(1);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(period));
        }

        DateTimeOffset startUtc = ConvertToUtc(startDate);
        DateTimeOffset endUtc = ConvertToUtc(endDate);

        return new DashboardPeriodRange(startUtc, endUtc);
    }

    private static DateTimeOffset ConvertToUtc(DateOnly date)
    {
        DateTime localDateTime = date.ToDateTime(TimeOnly.MinValue);

        DateTime utcDateTime = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified),
            BusinessTimeZone);

        return new DateTimeOffset(utcDateTime);
    }
}
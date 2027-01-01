using RestaurantManagementSystem.Application.Requests.Reports;

namespace RestaurantManagementSystem.Application.Services.Reports;

public static class ReportDateRangeCalculator
{
    private static readonly TimeZoneInfo BusinessTimeZone =BusinessClock.TimeZone;

    public static ReportDateRange Calculate(ReportDateRangeRequest request)
    {
        if (request.FromDate > request.ToDate)
        {
            throw new FluentValidation.ValidationException(new[]
            {
                new FluentValidation.Results.ValidationFailure(
                    nameof(request.FromDate),
                    "FromDate cannot be later than ToDate.")
            });
        }

        DateOnly endDateExclusive = request.ToDate.AddDays(1);

        DateTimeOffset startUtc = ConvertToUtc(request.FromDate);
        DateTimeOffset endUtc = ConvertToUtc(endDateExclusive);

        return new ReportDateRange(startUtc, endUtc);
    }

    private static DateTimeOffset ConvertToUtc(DateOnly date)
    {
        DateTime localDateTime = date.ToDateTime(TimeOnly.MinValue);

        DateTime utcDateTime = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(
                localDateTime,
                DateTimeKind.Unspecified),
            BusinessTimeZone);

        return new DateTimeOffset(utcDateTime);
    }
}
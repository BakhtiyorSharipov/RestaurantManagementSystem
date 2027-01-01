using RestaurantManagementSystem.Application.Requests.Reports;

namespace RestaurantManagementSystem.Application.Services.Reports;

public static class ReportDateRangeCalculator
{
    private static readonly TimeZoneInfo BusinessTimeZone =BusinessClock.TimeZone;

    private static readonly DateOnly MinDate = new(2000, 1, 1);
    private static readonly DateOnly MaxDate = new(2100, 12, 31);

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

        // Far-off dates (for example 9999-12-31) would overflow below and return a 500.
        if (request.FromDate < MinDate || request.ToDate > MaxDate)
        {
            throw new FluentValidation.ValidationException(new[]
            {
                new FluentValidation.Results.ValidationFailure(
                    nameof(request.ToDate),
                    $"Dates must be between {MinDate:yyyy-MM-dd} and {MaxDate:yyyy-MM-dd}.")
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
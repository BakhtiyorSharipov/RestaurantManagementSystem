using RestaurantManagementSystem.Application.Requests.Reports;
using RestaurantManagementSystem.Application.Services.Reports;

namespace RestaurantManagementSystem.UnitTests;

public class ReportDateRangeCalculatorTests
{
    [Fact]
    public void SingleDayIncludesTheFullDushanbeBusinessDay()
    {
        var day = new DateOnly(2026, 1, 1);
        var range = ReportDateRangeCalculator.Calculate(new ReportDateRangeRequest(day, day));

        Assert.Equal(new DateTimeOffset(2025, 12, 31, 19, 0, 0, TimeSpan.Zero), range.StartUtc);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 19, 0, 0, TimeSpan.Zero), range.EndUtc);
    }

    [Fact]
    public void ReversedDatesAreRejected()
    {
        var day = new DateOnly(2026, 1, 1);
        var request = new ReportDateRangeRequest(day, day.AddDays(-1));

        Assert.Throws<FluentValidation.ValidationException>(() => ReportDateRangeCalculator.Calculate(request));
    }
}

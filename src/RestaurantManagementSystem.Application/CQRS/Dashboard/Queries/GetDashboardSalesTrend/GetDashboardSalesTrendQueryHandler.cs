using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Enums;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dashboard;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Application.Services.Dashboard;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardSalesTrend;

public class GetDashboardSalesTrendQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetDashboardSalesTrendQuery, DashboardSalesTrendDto>
{
    private static readonly TimeZoneInfo BusinessTimeZone =BusinessClock.TimeZone;

    public async Task<DashboardSalesTrendDto> Handle(
        GetDashboardSalesTrendQuery request,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.Admin) &&
            currentUser.Role != nameof(EmployeeRole.SystemAdmin))
        {
            throw new ForbiddenException(
                "You are not authorized to access the dashboard.");
        }

        DashboardPeriodRange periodRange =
            DashboardPeriodCalculator.Calculate(request.Request.Period);

        DateTimeOffset startUtc = periodRange.StartUtc;
        DateTimeOffset endUtc = periodRange.EndUtc;

        var orders = await context.Orders
            .AsNoTracking()
            .Where(x =>
                x.Status == OrderStatus.Completed &&
                x.CompletedAtUtc.HasValue &&
                x.CompletedAtUtc >= startUtc &&
                x.CompletedAtUtc < endUtc)
            .Select(x => new
            {
                CompletedAt = x.CompletedAtUtc!.Value,
                x.TotalAmount
            })
            .ToListAsync(cancellationToken);

        var groupedOrders = orders
            .GroupBy(x =>
            {
                DateTime localDateTime =
                    TimeZoneInfo.ConvertTime(
                        x.CompletedAt,
                        BusinessTimeZone).DateTime;

                if (request.Request.Period == DashboardPeriod.Daily)
                {
                    return new DateTime(
                        localDateTime.Year,
                        localDateTime.Month,
                        localDateTime.Day,
                        localDateTime.Hour,
                        0,
                        0);
                }

                return localDateTime.Date;
            })
            .ToDictionary(
                x => x.Key,
                x => new
                {
                    Revenue = x.Sum(order => order.TotalAmount),
                    OrdersCount = x.Count()
                });

        DateTime localStart = TimeZoneInfo
            .ConvertTime(startUtc, BusinessTimeZone).DateTime;

        DateTime localEnd = TimeZoneInfo
            .ConvertTime(endUtc, BusinessTimeZone).DateTime;

        List<SalesTrendItemDto> items = [];

        DateTime currentBucket = localStart;

        while (currentBucket < localEnd)
        {
            groupedOrders.TryGetValue(currentBucket, out var bucket);

            DateTimeOffset bucketStartUtc = new(
                TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(
                        currentBucket,
                        DateTimeKind.Unspecified),
                    BusinessTimeZone));

            items.Add(new SalesTrendItemDto(
                bucketStartUtc,
                bucket?.Revenue ?? 0,
                bucket?.OrdersCount ?? 0));

            currentBucket = request.Request.Period == DashboardPeriod.Daily
                ? currentBucket.AddHours(1)
                : currentBucket.AddDays(1);
        }

        return new DashboardSalesTrendDto(
            startUtc,
            endUtc,
            items);
    }
}
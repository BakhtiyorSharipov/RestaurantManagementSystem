using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dashboard;
using RestaurantManagementSystem.Application.Services.Dashboard;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardOrderTypeBreakdown;

public class GetDashboardOrderTypeBreakdownQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetDashboardOrderTypeBreakdownQuery, DashboardOrderTypeBreakdownDto>
{
    public async Task<DashboardOrderTypeBreakdownDto> Handle(
        GetDashboardOrderTypeBreakdownQuery request,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.Admin) &&
            currentUser.Role != nameof(EmployeeRole.SystemAdmin))
        {
            throw new UnauthorizedAccessException(
                "You are not authorized to access the dashboard.");
        }

        DashboardPeriodRange periodRange =
            DashboardPeriodCalculator.Calculate(request.Request.Period);

        DateTimeOffset startUtc = periodRange.StartUtc;
        DateTimeOffset endUtc = periodRange.EndUtc;

        var groupedOrders = await context.Orders
            .AsNoTracking()
            .Where(x =>
                x.Status == OrderStatus.Completed &&
                x.CompletedAtUtc >= startUtc &&
                x.CompletedAtUtc < endUtc)
            .GroupBy(x => x.OrderType)
            .Select(group => new
            {
                OrderType = group.Key,
                OrdersCount = group.Count(),
                Revenue = group.Sum(x => x.TotalAmount)
            })
            .ToListAsync(cancellationToken);

        int totalOrders = groupedOrders.Sum(x => x.OrdersCount);

        List<OrderTypeBreakdownDto> items = groupedOrders
            .Select(x => new OrderTypeBreakdownDto(
                x.OrderType,
                x.OrdersCount,
                x.Revenue,
                totalOrders == 0
                    ? 0
                    : Math.Round((decimal)x.OrdersCount / totalOrders * 100, 2)))
            .OrderByDescending(x => x.OrdersCount)
            .ToList();

        return new DashboardOrderTypeBreakdownDto(
            startUtc,
            endUtc,
            totalOrders,
            items);
    }
}
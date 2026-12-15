using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dashboard;
using RestaurantManagementSystem.Application.Services.Dashboard;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardOrderStatistics;

public class GetDashboardOrderStatisticsQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetDashboardOrderStatisticsQuery, DashboardOrderStatisticsDto>
{
    public async Task<DashboardOrderStatisticsDto> Handle(
        GetDashboardOrderStatisticsQuery request,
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

        var orders = context.Orders
            .AsNoTracking()
            .Where(x =>
                (x.CompletedAtUtc >= startUtc && x.CompletedAtUtc < endUtc) ||
                (x.CancelledAtUtc >= startUtc && x.CancelledAtUtc < endUtc));

        int totalOrders = await orders.CountAsync(cancellationToken);

        int completedOrders = await orders.CountAsync(
            x => x.Status == OrderStatus.Completed,
            cancellationToken);

        int cancelledOrders = await orders.CountAsync(
            x => x.Status == OrderStatus.Cancelled,
            cancellationToken);

        decimal totalRevenue = await orders
            .Where(x => x.Status == OrderStatus.Completed)
            .SumAsync(x => (decimal?)x.TotalAmount, cancellationToken) ?? 0;

        decimal averageOrderValue = completedOrders == 0
            ? 0
            : totalRevenue / completedOrders;

        decimal completionRate = totalOrders == 0
            ? 0
            : (decimal)completedOrders / totalOrders * 100;

        return new DashboardOrderStatisticsDto(
            startUtc,
            endUtc,
            totalOrders,
            completedOrders,
            cancelledOrders,
            averageOrderValue,
            Math.Round(completionRate, 2));
    }
}
using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dashboard;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Services.Dashboard;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardSummary;

public class GetDashboardSummaryQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetDashboardSummaryQuery, DashboardSummaryDto>
{
    public async Task<DashboardSummaryDto> Handle(
        GetDashboardSummaryQuery request,
        CancellationToken cancellationToken)
    {
        UserData currentUser = userDataProvider.GetCurrentUser();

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

        var completedOrdersQuery = context.Orders
            .AsNoTracking()
            .Where(x =>
                x.Status == OrderStatus.Completed &&
                x.CompletedAtUtc >= startUtc &&
                x.CompletedAtUtc < endUtc);

        decimal totalRevenue = await completedOrdersQuery
            .SumAsync(x => (decimal?)x.TotalAmount, cancellationToken) ?? 0;

        int completedOrdersCount = await completedOrdersQuery
            .CountAsync(cancellationToken);

        decimal costOfGoodsSold = await context.OrderItems
            .AsNoTracking()
            .Where(x => context.Orders.Any(order =>
                order.Id == x.OrderId &&
                order.Status == OrderStatus.Completed &&
                order.CompletedAtUtc >= startUtc &&
                order.CompletedAtUtc < endUtc))
            .SumAsync(
                x => (decimal?)(x.UnitCost * x.Quantity),
                cancellationToken) ?? 0;

        decimal totalExpenses = await context.Expenses
            .AsNoTracking()
            .Where(x =>
                x.CreatedAtUtc >= startUtc &&
                x.CreatedAtUtc < endUtc)
            .SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0;

        int cancelledOrdersCount = await context.Orders
            .AsNoTracking()
            .CountAsync(x =>
                x.Status == OrderStatus.Cancelled &&
                x.CancelledAtUtc >= startUtc &&
                x.CancelledAtUtc < endUtc,
                cancellationToken);

        decimal netProfit =
            totalRevenue - costOfGoodsSold - totalExpenses;

        return new DashboardSummaryDto(
            startUtc,
            endUtc,
            totalRevenue,
            costOfGoodsSold,
            totalExpenses,
            netProfit,
            completedOrdersCount,
            cancelledOrdersCount);
    }
}
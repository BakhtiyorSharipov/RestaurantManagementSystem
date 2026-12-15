using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Reports;
using RestaurantManagementSystem.Application.Services.Reports;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetProfitLossReport;

public class GetProfitLossReportQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetProfitLossReportQuery, ProfitLossReportDto>
{
    public async Task<ProfitLossReportDto> Handle(
        GetProfitLossReportQuery request,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.Admin) &&
            currentUser.Role != nameof(EmployeeRole.SystemAdmin))
        {
            throw new UnauthorizedAccessException(
                "You are not authorized to access reports.");
        }

        ReportDateRange dateRange =
            ReportDateRangeCalculator.Calculate(request.Request.DateRange);

        DateTimeOffset startUtc = dateRange.StartUtc;
        DateTimeOffset endUtc = dateRange.EndUtc;

        var completedOrdersQuery = context.Orders
            .AsNoTracking()
            .Where(order =>
                order.Status == OrderStatus.Completed &&
                order.CompletedAtUtc >= startUtc &&
                order.CompletedAtUtc < endUtc);

        decimal revenue = await completedOrdersQuery
            .Join(
                context.Payments.AsNoTracking()
                    .Where(payment => payment.Status == PaymentStatus.Succeeded),
                order => order.Id,
                payment => payment.OrderId,
                (order, payment) => payment.Amount)
            .SumAsync(
                amount => (decimal?)amount,
                cancellationToken) ?? 0;

        decimal costOfGoodsSold = await context.OrderItems
            .AsNoTracking()
            .Where(item => completedOrdersQuery.Any(order =>
                order.Id == item.OrderId))
            .SumAsync(
                item => (decimal?)(item.UnitCost * item.Quantity),
                cancellationToken) ?? 0;

        decimal totalExpenses = await context.Expenses
            .AsNoTracking()
            .Where(expense =>
                expense.CreatedAtUtc >= startUtc &&
                expense.CreatedAtUtc < endUtc)
            .SumAsync(
                expense => (decimal?)expense.Amount,
                cancellationToken) ?? 0;

        decimal grossProfit = revenue - costOfGoodsSold;
        decimal netProfit = grossProfit - totalExpenses;

        return new ProfitLossReportDto(
            startUtc,
            endUtc,
            revenue,
            costOfGoodsSold,
            grossProfit,
            totalExpenses,
            netProfit);
    }
}
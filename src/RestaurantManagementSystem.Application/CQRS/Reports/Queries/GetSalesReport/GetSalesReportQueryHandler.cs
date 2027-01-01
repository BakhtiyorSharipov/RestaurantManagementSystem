using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Reports;
using RestaurantManagementSystem.Application.Services.Reports;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetSalesReport;

public class GetSalesReportQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetSalesReportQuery, SalesReportDto>
{
    public async Task<SalesReportDto> Handle(
        GetSalesReportQuery request,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.Admin) &&
            currentUser.Role != nameof(EmployeeRole.SystemAdmin))
        {
            throw new ForbiddenException(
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

        int completedOrdersCount = await completedOrdersQuery
            .CountAsync(cancellationToken);

        int cancelledOrdersCount = await context.Orders
            .AsNoTracking()
            .CountAsync(order =>
                order.Status == OrderStatus.Cancelled &&
                order.CancelledAtUtc >= startUtc &&
                order.CancelledAtUtc < endUtc,
                cancellationToken);

        decimal totalRevenue = await completedOrdersQuery
            .Join(
                context.Payments.AsNoTracking(),
                order => order.Id,
                payment => payment.OrderId,
                (order, payment) => payment)
            .Where(payment => payment.Status == PaymentStatus.Succeeded)
            .SumAsync(
                payment => (decimal?)payment.Amount,
                cancellationToken) ?? 0;

        var byPayment = await completedOrdersQuery
            .Join(
                context.Payments.AsNoTracking(),
                order => order.Id,
                payment => payment.OrderId,
                (order, payment) => payment)
            .Where(payment => payment.Status == PaymentStatus.Succeeded)
            .GroupBy(payment => new { payment.Method, payment.Provider })
            .Select(group => new SalesByPaymentDto(
                group.Key.Method,
                group.Key.Provider,
                group.Count(),
                group.Sum(payment => payment.Amount)))
            .ToListAsync(cancellationToken);

        decimal averageOrderValue = completedOrdersCount == 0
            ? 0
            : totalRevenue / completedOrdersCount;

        return new SalesReportDto(
            startUtc,
            endUtc,
            totalRevenue,
            completedOrdersCount,
            cancelledOrdersCount,
            Math.Round(averageOrderValue, 2),
            byPayment
                .OrderByDescending(x => x.Amount)
                .ToList());
    }
}
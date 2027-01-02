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

        var sold = await completedOrdersQuery
            .Join(
                context.Payments.AsNoTracking().Where(payment => payment.Status == PaymentStatus.Succeeded),
                order => order.Id,
                payment => payment.OrderId,
                (order, payment) => new { order.CustomerId, payment.Method, payment.Amount })
            .GroupBy(x => new { x.CustomerId, IsAccount = x.Method == PaymentMethod.Account })
            .Select(g => new { g.Key.CustomerId, g.Key.IsAccount, Count = g.Count(), Amount = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);

        var customerIds = sold.Where(x => x.CustomerId != null).Select(x => x.CustomerId!.Value).Distinct().ToList();
        var names = await context.Customers
            .AsNoTracking()
            .Where(x => customerIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);

        var received = await context.CustomerPayments
            .AsNoTracking()
            .Where(x => x.CancelledAtUtc == null && x.ReceivedAtUtc >= startUtc && x.ReceivedAtUtc < endUtc)
            .GroupBy(x => new { x.Method, x.Provider })
            .Select(g => new SalesByPaymentDto(g.Key.Method, g.Key.Provider, g.Count(), g.Sum(x => x.Amount)))
            .ToListAsync(cancellationToken);

        var walkIn = sold.Where(x => x.CustomerId == null).ToList();
        var regular = sold.Where(x => x.CustomerId != null).ToList();

        var customers = new CustomerSalesDto(
            walkIn.Sum(x => x.Count),
            walkIn.Sum(x => x.Amount),
            regular.Sum(x => x.Count),
            regular.Sum(x => x.Amount),
            regular.Where(x => x.IsAccount).Sum(x => x.Amount),
            regular
                .GroupBy(x => x.CustomerId!.Value)
                .Select(g => new CustomerSalesRowDto(
                    g.Key,
                    names.GetValueOrDefault(g.Key, "?"),
                    g.Sum(x => x.Count),
                    g.Sum(x => x.Amount),
                    g.Where(x => x.IsAccount).Sum(x => x.Amount)))
                .OrderByDescending(x => x.Revenue)
                .Take(50)
                .ToList(),
            received.Sum(x => x.Amount),
            received.OrderByDescending(x => x.Amount).ToList());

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
                .ToList(),
            customers);
    }
}
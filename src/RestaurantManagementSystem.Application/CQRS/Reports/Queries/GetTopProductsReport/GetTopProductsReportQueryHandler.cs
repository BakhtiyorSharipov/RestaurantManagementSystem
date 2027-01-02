using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Services.Reports;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetTopProductsReport;

public class GetTopProductsReportQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetTopProductsReportQuery, TopProductsReportDto>
{
    public async Task<TopProductsReportDto> Handle(
        GetTopProductsReportQuery request,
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

        var productsData = await context.Orders
            .AsNoTracking()
            .Where(order =>
                order.Status == OrderStatus.Completed &&
                order.CompletedAtUtc >= startUtc &&
                order.CompletedAtUtc < endUtc)
            .Join(
                context.Payments.AsNoTracking()
                    .Where(payment => payment.Status == PaymentStatus.Succeeded),
                order => order.Id,
                payment => payment.OrderId,
                (order, payment) => order)
            .Join(
                context.OrderItems.AsNoTracking(),
                order => order.Id,
                item => item.OrderId,
                (order, item) => item)
            .GroupBy(item => new
            {
                item.ProductId,
                item.ProductName,
                item.Unit
            })
            .Select(group => new
            {
                group.Key.ProductId,
                group.Key.ProductName,
                group.Key.Unit,
                QuantitySold = group.Sum(x => x.Quantity),
                TotalRevenue = group.Sum(x => x.LineTotal)
            })
            // Revenue first: quantities in different units (pieces, kg, g) cannot be compared.
            .OrderByDescending(x => x.TotalRevenue)
            .ThenByDescending(x => x.QuantitySold)
            .Take(request.Request.Limit)
            .ToListAsync(cancellationToken);

        List<ReportTopSellingProductDto> products = productsData
            .Select(x => new ReportTopSellingProductDto(
                x.ProductId,
                x.ProductName,
                x.QuantitySold,
                x.TotalRevenue,
                x.Unit))
            .ToList();

        return new TopProductsReportDto(
            startUtc,
            endUtc,
            products);
    }
}
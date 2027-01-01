using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dashboard;
using RestaurantManagementSystem.Application.Services.Dashboard;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardTopProducts;

public class GetDashboardTopProductsQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetDashboardTopProductsQuery, DashboardTopProductsDto>
{
    public async Task<DashboardTopProductsDto> Handle(
        GetDashboardTopProductsQuery request,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.Admin) &&
            currentUser.Role != nameof(EmployeeRole.SystemAdmin))
        {
            throw new ForbiddenException(
                "You are not authorized to access the dashboard.");
        }

        var periodRange = DashboardPeriodCalculator.Calculate(request.Request.Period);

        DateTimeOffset startUtc = periodRange.StartUtc;
        DateTimeOffset endUtc = periodRange.EndUtc;

        var productsData = await context.Orders
            .AsNoTracking()
            .Where(x =>
                x.Status == OrderStatus.Completed &&
                x.CompletedAtUtc >= startUtc &&
                x.CompletedAtUtc < endUtc)
            .Join(
                context.OrderItems.AsNoTracking(),
                order => order.Id,
                item => item.OrderId,
                (order, item) => item)
            .GroupBy(x => new
            {
                x.ProductId,
                x.ProductName,
                x.Unit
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

        List<TopSellingProductDto> products = productsData
            .Select(x => new TopSellingProductDto(
                x.ProductId,
                x.ProductName,
                x.QuantitySold,
                x.TotalRevenue,
                x.Unit))
            .ToList();

        return new DashboardTopProductsDto(
            startUtc,
            endUtc,
            products);
    }
}
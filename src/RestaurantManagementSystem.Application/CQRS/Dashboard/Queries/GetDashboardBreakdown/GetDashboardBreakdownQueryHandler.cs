using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dashboard;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Services.Dashboard;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardBreakdown;

public class GetDashboardBreakdownQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetDashboardBreakdownQuery, DashboardBreakdownDto>
{
    public async Task<DashboardBreakdownDto> Handle(
        GetDashboardBreakdownQuery request,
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

        var revenueByCategoryData = await context.Orders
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
            .Join(
                context.Products.AsNoTracking(),
                item => item.ProductId,
                product => product.Id,
                (item, product) => new
                {
                    product.CategoryId,
                    item.LineTotal
                })
            .GroupBy(x => x.CategoryId)
            .Select(group => new
            {
                CategoryId = group.Key,
                Revenue = group.Sum(x => x.LineTotal)
            })
            .OrderByDescending(x => x.Revenue)
            .ToListAsync(cancellationToken);

        var categoryIds = revenueByCategoryData
            .Select(x => x.CategoryId)
            .ToList();

        var categoryNames = await context.Categories
            .AsNoTracking()
            .Where(x => categoryIds.Contains(x.Id))
            .ToDictionaryAsync(
                x => x.Id,
                x => x.Name,
                cancellationToken);

        List<RevenueCategoryDto> revenueByCategory = revenueByCategoryData
            .Select(x => new RevenueCategoryDto(
                x.CategoryId,
                categoryNames[x.CategoryId],
                x.Revenue))
            .ToList();
        
        var expensesByCategoryData = await context.Expenses
            .AsNoTracking()
            .Where(x =>
                x.CreatedAtUtc >= startUtc &&
                x.CreatedAtUtc < endUtc)
            .GroupBy(x => x.ExpenseCategoryId)
            .Select(group => new
            {
                CategoryId = group.Key,
                TotalAmount = group.Sum(x => x.Amount)
            })
            .OrderByDescending(x => x.TotalAmount)
            .ToListAsync(cancellationToken);

        var expenseCategoryIds = expensesByCategoryData
            .Select(x => x.CategoryId)
            .ToList();

        var expenseCategoryNames = await context.ExpenseCategories
            .AsNoTracking()
            .Where(x => expenseCategoryIds.Contains(x.Id))
            .ToDictionaryAsync(
                x => x.Id,
                x => x.Name,
                cancellationToken);

        List<ExpenseCategoryBreakdownDto> expensesByCategory =
            expensesByCategoryData
                .Select(x => new ExpenseCategoryBreakdownDto(
                    x.CategoryId,
                    expenseCategoryNames[x.CategoryId],
                    x.TotalAmount))
                .ToList();

        return new DashboardBreakdownDto(
            startUtc,
            endUtc,
            revenueByCategory,
            expensesByCategory);
    }
}
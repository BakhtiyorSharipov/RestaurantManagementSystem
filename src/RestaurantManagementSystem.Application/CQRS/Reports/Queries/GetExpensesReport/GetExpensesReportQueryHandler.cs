using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Reports;
using RestaurantManagementSystem.Application.Services.Reports;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetExpensesReport;

public class GetExpensesReportQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetExpensesReportQuery, ExpensesReportDto>
{
    public async Task<ExpensesReportDto> Handle(
        GetExpensesReportQuery request,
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

        var expensesData = await context.Expenses
            .AsNoTracking()
            .Where(expense =>
                expense.CreatedAtUtc >= startUtc &&
                expense.CreatedAtUtc < endUtc)
            .GroupBy(expense => new
            {
                expense.ExpenseCategoryId,
                expense.CategoryEntity.Name
            })
            .Select(group => new
            {
                CategoryId = group.Key.ExpenseCategoryId,
                CategoryName = group.Key.Name,
                TotalAmount = group.Sum(x => x.Amount),
                ExpensesCount = group.Count()
            })
            .OrderByDescending(x => x.TotalAmount)
            .ToListAsync(cancellationToken);

        List<ExpenseReportCategoryDto> categories = expensesData
            .Select(x => new ExpenseReportCategoryDto(
                x.CategoryId,
                x.CategoryName,
                x.TotalAmount,
                x.ExpensesCount))
            .ToList();

        decimal totalExpenses = expensesData.Sum(x => x.TotalAmount);

        return new ExpensesReportDto(
            startUtc,
            endUtc,
            totalExpenses,
            categories);
    }
}
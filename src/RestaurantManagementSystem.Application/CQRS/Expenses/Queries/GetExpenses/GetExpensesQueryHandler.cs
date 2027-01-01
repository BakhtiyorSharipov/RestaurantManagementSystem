using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.Expenses;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Queries.GetExpenses;

public class GetExpensesQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetExpensesQuery, PaginationResponse<ExpenseDto>>
{
    public async Task<PaginationResponse<ExpenseDto>> Handle(
        GetExpensesQuery query,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new ForbiddenException(
                "You are not allowed to view expenses.");
        }

        var request = query.Request;

        var expensesQuery =
            from expense in context.Expenses.AsNoTracking()
            join category in context.ExpenseCategories.AsNoTracking()
                on expense.ExpenseCategoryId equals category.Id
            select new
            {
                Expense = expense,
                CategoryName = category.Name
            };

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();

            expensesQuery = expensesQuery.Where(x =>
                (x.Expense.Description != null &&
                 x.Expense.Description.ToLower().Contains(search)) ||
                x.CategoryName.ToLower().Contains(search));
        }

        if (request.ExpenseCategoryId.HasValue)
        {
            expensesQuery = expensesQuery.Where(
                x => x.Expense.ExpenseCategoryId == request.ExpenseCategoryId.Value);
        }

        if (request.CreatedBy.HasValue)
        {
            expensesQuery = expensesQuery.Where(
                x => x.Expense.CreatedBy == request.CreatedBy.Value);
        }

        if (request.MinAmount.HasValue)
        {
            expensesQuery = expensesQuery.Where(
                x => x.Expense.Amount >= request.MinAmount.Value);
        }

        if (request.MaxAmount.HasValue)
        {
            expensesQuery = expensesQuery.Where(
                x => x.Expense.Amount <= request.MaxAmount.Value);
        }

        // PostgreSQL accepts only UTC offsets; a client may send +05:00.
        var startUtc = request.StartDate?.ToUniversalTime();
        var endUtc = request.EndDate?.ToUniversalTime();

        if (request.StartDate.HasValue)
        {
            expensesQuery = expensesQuery.Where(
                x => x.Expense.SpentAtUtc >= startUtc);
        }

        if (request.EndDate.HasValue)
        {
            expensesQuery = expensesQuery.Where(
                x => x.Expense.SpentAtUtc < endUtc);
        }

        var totalCount = await expensesQuery.CountAsync(cancellationToken);

        var expenses = await expensesQuery
            .OrderByDescending(x => x.Expense.SpentAtUtc)
            .ThenByDescending(x => x.Expense.Id)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(x => new ExpenseDto(
                x.Expense.Id,
                x.Expense.ExpenseCategoryId,
                x.CategoryName,
                x.Expense.Amount,
                x.Expense.Description,
                x.Expense.CreatedBy,
                x.Expense.CreatedAtUtc,
                x.Expense.SpentAtUtc))
            .ToListAsync(cancellationToken);

        return new PaginationResponse<ExpenseDto>(
            request.Page,
            request.PageSize,
            totalCount,
            expenses);
    }
}
using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Expenses;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Queries.GetExpenseById;

public class GetExpenseByIdQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetExpenseByIdQuery, ExpenseDto>
{
    public async Task<ExpenseDto> Handle(
        GetExpenseByIdQuery query,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new ForbiddenException(
                "You are not allowed to view expenses.");
        }

        var expense = await (
            from expenseEntity in context.Expenses.AsNoTracking()
            join category in context.ExpenseCategories.AsNoTracking()
                on expenseEntity.ExpenseCategoryId equals category.Id
            where expenseEntity.Id == query.Id
            select new ExpenseDto(
                expenseEntity.Id,
                expenseEntity.ExpenseCategoryId,
                category.Name,
                expenseEntity.Amount,
                expenseEntity.Description,
                expenseEntity.CreatedBy,
                expenseEntity.CreatedAtUtc,
                expenseEntity.SpentAtUtc)
        ).FirstOrDefaultAsync(cancellationToken);

        if (expense is null)
        {
            throw new KeyNotFoundException("Expense was not found.");
        }

        return expense;
    }
}
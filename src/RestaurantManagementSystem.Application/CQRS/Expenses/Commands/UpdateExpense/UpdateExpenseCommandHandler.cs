using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Expenses;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Commands.UpdateExpense;

public class UpdateExpenseCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<UpdateExpenseCommand, ExpenseDto>
{
    public async Task<ExpenseDto> Handle(UpdateExpenseCommand command, CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new ForbiddenException("You are not allowed to change expenses.");
        }

        var expense = await context.Expenses
            .FirstOrDefaultAsync(x => x.Id == command.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Expense was not found.");

        var request = command.Request;

        // The expense may keep its current category even if that category was deactivated since.
        var category = await context.ExpenseCategories
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == request.ExpenseCategoryId &&
                     (x.IsActive || x.Id == expense.ExpenseCategoryId),
                cancellationToken)
            ?? throw new KeyNotFoundException("Active expense category was not found.");

        expense.ExpenseCategoryId = category.Id;
        expense.Amount = request.Amount;
        expense.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();

        // Keep the exact time if the day did not change.
        if (BusinessClock.DateOf(expense.SpentAtUtc) != request.SpentOn)
        {
            expense.SpentAtUtc = BusinessClock.MomentOn(request.SpentOn);
        }

        expense.UpdatedBy = currentUser.Id;
        expense.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await context.SaveChangesAsync(cancellationToken);

        return new ExpenseDto(
            expense.Id,
            expense.ExpenseCategoryId,
            category.Name,
            expense.Amount,
            expense.Description,
            expense.CreatedBy,
            expense.CreatedAtUtc,
            expense.SpentAtUtc);
    }
}

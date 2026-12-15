using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.ReactivateExpenseCategory;

public class ReactivateExpenseCategoryCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<ReactivateExpenseCategoryCommand>
{
    public async Task Handle(
        ReactivateExpenseCategoryCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to reactivate expense categories.");
        }

        var category = await context.ExpenseCategories
            .FirstOrDefaultAsync(
                x => x.Id == command.Id,
                cancellationToken);

        if (category is null)
        {
            throw new KeyNotFoundException("Expense category was not found.");
        }

        if (category.IsActive)
        {
            throw new InvalidOperationException(
                "Expense category is already active.");
        }

        category.IsActive = true;

        await context.SaveChangesAsync(cancellationToken);
    }
}
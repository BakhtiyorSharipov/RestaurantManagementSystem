using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.DeactivateExpenseCategory;

public class DeactivateExpenseCategoryCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<DeactivateExpenseCategoryCommand>
{
    public async Task Handle(
        DeactivateExpenseCategoryCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to deactivate expense categories.");
        }

        var category = await context.ExpenseCategories
            .FirstOrDefaultAsync(
                x => x.Id == command.Id,
                cancellationToken);

        if (category is null)
        {
            throw new KeyNotFoundException("Expense category was not found.");
        }

        if (!category.IsActive)
        {
            throw new InvalidOperationException(
                "Expense category is already deactivated.");
        }

        category.IsActive = false;

        await context.SaveChangesAsync(cancellationToken);
    }
}
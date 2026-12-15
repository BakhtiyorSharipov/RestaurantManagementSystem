using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.ExpenseCategories;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.UpdateExpenseCategory;

public class UpdateExpenseCategoryCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<UpdateExpenseCategoryCommand, ExpenseCategoryDto>
{
    public async Task<ExpenseCategoryDto> Handle(
        UpdateExpenseCategoryCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to update expense categories.");
        }

        var category = await context.ExpenseCategories
            .FirstOrDefaultAsync(
                x => x.Id == command.Id,
                cancellationToken);

        if (category is null)
        {
            throw new KeyNotFoundException("Expense category was not found.");
        }

        var name = command.Request.Name.Trim();

        var categoryExists = await context.ExpenseCategories.AnyAsync(
            x => x.Id != command.Id &&
                 x.Name.ToLower() == name.ToLower(),
            cancellationToken);

        if (categoryExists)
        {
            throw new InvalidOperationException(
                "An expense category with this name already exists.");
        }

        category.Name = name;

        await context.SaveChangesAsync(cancellationToken);

        return new ExpenseCategoryDto(
            category.Id,
            category.Name,
            category.IsActive,
            category.CreatedAtUtc);
    }
}
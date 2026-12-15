using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.ExpenseCategories;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.CreateExpenseCategory;

public class CreateExpenseCategoryCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<CreateExpenseCategoryCommand, ExpenseCategoryDto>
{
    public async Task<ExpenseCategoryDto> Handle(
        CreateExpenseCategoryCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to create expense categories.");
        }

        var name = command.Request.Name.Trim();

        var categoryExists = await context.ExpenseCategories
            .AnyAsync(
                x => x.Name.ToLower() == name.ToLower(),
                cancellationToken);

        if (categoryExists)
        {
            throw new InvalidOperationException(
                "An expense category with this name already exists.");
        }

        var category = new ExpenseCategoryEntity
        {
            Id = Guid.NewGuid(),
            Name = name,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        await context.ExpenseCategories.AddAsync(
            category,
            cancellationToken);

        await context.SaveChangesAsync(cancellationToken);

        return new ExpenseCategoryDto(
            category.Id,
            category.Name,
            category.IsActive,
            category.CreatedAtUtc);
    }
}
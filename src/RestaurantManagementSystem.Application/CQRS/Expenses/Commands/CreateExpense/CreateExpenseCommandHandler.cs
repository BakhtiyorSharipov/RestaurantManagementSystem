using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Expenses;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Commands.CreateExpense;

public class CreateExpenseCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<CreateExpenseCommand, ExpenseDto>
{
    public async Task<ExpenseDto> Handle(
        CreateExpenseCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new ForbiddenException(
                "You are not allowed to create expenses.");
        }

        var category = await context.ExpenseCategories
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == command.Request.ExpenseCategoryId &&
                     x.IsActive,
                cancellationToken);

        if (category is null)
        {
            throw new KeyNotFoundException(
                "Active expense category was not found.");
        }

        var expense = new ExpenseEntity
        {
            Id = Guid.NewGuid(),
            ExpenseCategoryId = category.Id,
            Amount = command.Request.Amount,
            Description = string.IsNullOrWhiteSpace(command.Request.Description)
                ? null
                : command.Request.Description.Trim(),
            CreatedBy = currentUser.Id,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            SpentAtUtc = command.Request.SpentOn is { } day
                ? Services.BusinessClock.MomentOn(day)
                : DateTimeOffset.UtcNow
        };

        await context.Expenses.AddAsync(expense, cancellationToken);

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
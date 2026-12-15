using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.ExpenseCategories;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Queries.GetExpenseCategoryById;

public class GetExpenseCategoryByIdQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetExpenseCategoryByIdQuery, ExpenseCategoryDto>
{
    public async Task<ExpenseCategoryDto> Handle(
        GetExpenseCategoryByIdQuery query,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to view expense categories.");
        }

        var category = await context.ExpenseCategories
            .AsNoTracking()
            .Where(x => x.Id == query.Id)
            .Select(x => new ExpenseCategoryDto(
                x.Id,
                x.Name,
                x.IsActive,
                x.CreatedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);

        if (category is null)
        {
            throw new KeyNotFoundException("Expense category was not found.");
        }

        return category;
    }
}
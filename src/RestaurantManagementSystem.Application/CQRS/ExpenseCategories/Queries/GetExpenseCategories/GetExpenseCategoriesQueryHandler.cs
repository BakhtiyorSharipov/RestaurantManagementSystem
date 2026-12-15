using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.ExpenseCategories;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Queries.GetExpenseCategories;

public class GetExpenseCategoriesQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetExpenseCategoriesQuery, PaginationResponse<ExpenseCategoryDto>>
{
    public async Task<PaginationResponse<ExpenseCategoryDto>> Handle(
        GetExpenseCategoriesQuery query,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to view expense categories.");
        }

        var request = query.Request;

        var categoriesQuery = context.ExpenseCategories.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();

            categoriesQuery = categoriesQuery.Where(
                x => x.Name.ToLower().Contains(search));
        }

        if (request.IsActive.HasValue)
        {
            categoriesQuery = categoriesQuery.Where(
                x => x.IsActive == request.IsActive.Value);
        }

        var totalCount = await categoriesQuery.CountAsync(cancellationToken);

        var categories = await categoriesQuery
            .OrderBy(x => x.Name)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(x => new ExpenseCategoryDto(
                x.Id,
                x.Name,
                x.IsActive,
                x.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new PaginationResponse<ExpenseCategoryDto>(
            request.Page,
            request.PageSize,
            totalCount,
            categories);
    }
}
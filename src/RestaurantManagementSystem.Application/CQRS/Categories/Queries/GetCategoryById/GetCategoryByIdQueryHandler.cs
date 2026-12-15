using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Categories;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Queries.GetCategoryById;

public class GetCategoryByIdQueryHandler : IRequestHandler<GetCategoryByIdQuery, CategoryDto>
{
    private readonly IRestaurantDbContext _context;
    private readonly IUserDataProvider _userDataProvider;

    public GetCategoryByIdQueryHandler(
        IRestaurantDbContext context,
        IUserDataProvider userDataProvider)
    {
        _context = context;
        _userDataProvider = userDataProvider;
    }

    public async Task<CategoryDto> Handle(
        GetCategoryByIdQuery request,
        CancellationToken cancellationToken)
    {
        var currentUser = _userDataProvider.GetCurrentUser();

        if (!Enum.TryParse<EmployeeRole>(currentUser.Role, out var currentRole))
        {
            throw new UnauthorizedAccessException("Invalid user role.");
        }

        if (currentRole != EmployeeRole.SystemAdmin &&
            currentRole != EmployeeRole.Admin &&
            currentRole != EmployeeRole.Cashier &&
            currentRole != EmployeeRole.Cook)
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to view categories.");
        }

        var query = _context.Categories.AsNoTracking();

        if (currentRole == EmployeeRole.Cashier ||
            currentRole == EmployeeRole.Cook)
        {
            query = query.Where(category => category.IsActive);
        }

        var category = await query
            .Where(category => category.Id == request.Id)
            .Select(category => new CategoryDto(
                category.Id,
                category.Name,
                category.IsActive,
                category.CreatedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);

        if (category is null)
        {
            throw new KeyNotFoundException("Category not found.");
        }

        return category;
    }
}

using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Categories;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Queries.GetCategories;

public class GetCategoriesQueryHandler
    : IRequestHandler<GetCategoriesQuery, PaginationResponse<CategoryDto>>
{
    private readonly IRestaurantDbContext _context;
    private readonly IUserDataProvider _userDataProvider;

    public GetCategoriesQueryHandler(
        IRestaurantDbContext context,
        IUserDataProvider userDataProvider)
    {
        _context = context;
        _userDataProvider = userDataProvider;
    }

    public async Task<PaginationResponse<CategoryDto>> Handle(
        GetCategoriesQuery request,
        CancellationToken cancellationToken)
    {
        var currentUser = _userDataProvider.GetCurrentUser();

        if (!Enum.TryParse<EmployeeRole>(currentUser.Role, out var currentRole))
        {
            throw new UnauthorizedAccessException("Invalid user role.");
        }

        var query = _context.Categories.AsNoTracking();

        if (currentRole == EmployeeRole.Cashier ||
            currentRole == EmployeeRole.Cook)
        {
            query = query.Where(category => category.IsActive);
        }
        else if (currentRole != EmployeeRole.Admin &&
                 currentRole != EmployeeRole.SystemAdmin)
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to view categories.");
        }

        if (!string.IsNullOrWhiteSpace(request.Request.Search))
        {
            var search = request.Request.Search.Trim().ToLower();

            query = query.Where(category =>
                category.Name.ToLower().Contains(search));
        }

        if (currentRole == EmployeeRole.Admin ||
            currentRole == EmployeeRole.SystemAdmin)
        {
            if (request.Request.IsActive.HasValue)
            {
                query = query.Where(category =>
                    category.IsActive == request.Request.IsActive.Value);
            }
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var categories = await query
            .OrderBy(category => category.Name)
            .ThenBy(category => category.Id)
            .Skip((request.Request.Page - 1) * request.Request.PageSize)
            .Take(request.Request.PageSize)
            .Select(category => new CategoryDto(
                category.Id,
                category.Name,
                category.IsActive,
                category.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return new PaginationResponse<CategoryDto>(
            request.Request.Page,
            request.Request.PageSize,
            totalCount,
            categories);
    }
}

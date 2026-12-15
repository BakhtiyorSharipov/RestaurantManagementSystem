using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Queries.GetEmployees;

public class GetEmployeesQueryHandler
    : IRequestHandler<GetEmployeesQuery, PaginationResponse<EmployeeDto>>
{
    private readonly IRestaurantDbContext _context;
    private readonly IUserDataProvider _userDataProvider;

    public GetEmployeesQueryHandler(
        IRestaurantDbContext context,
        IUserDataProvider userDataProvider)
    {
        _context = context;
        _userDataProvider = userDataProvider;
    }

    public async Task<PaginationResponse<EmployeeDto>> Handle(
        GetEmployeesQuery request,
        CancellationToken cancellationToken)
    {
        var currentUser = _userDataProvider.GetCurrentUser();

        if (!Enum.TryParse<EmployeeRole>(currentUser.Role, out var currentRole))
        {
            throw new UnauthorizedAccessException("Invalid user role.");
        }

        if (currentRole != EmployeeRole.SystemAdmin &&
            currentRole != EmployeeRole.Admin)
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to view employees.");
        }

        var query = _context.Employees.AsNoTracking();

        if (currentRole == EmployeeRole.Admin)
        {
            query = query.Where(employee =>
                employee.Role == EmployeeRole.Cashier ||
                employee.Role == EmployeeRole.Cook);
        }

        if (!string.IsNullOrWhiteSpace(request.Request.Search))
        {
            var search = request.Request.Search.Trim().ToLower();

            query = query.Where(employee =>
                employee.Username.ToLower().Contains(search) ||
                employee.FullName.ToLower().Contains(search));
        }

        if (request.Request.Role.HasValue)
        {
            query = query.Where(employee =>
                employee.Role == request.Request.Role.Value);
        }

        if (request.Request.IsActive.HasValue)
        {
            query = query.Where(employee =>
                employee.IsActive == request.Request.IsActive.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var employees = await query
            .OrderBy(employee => employee.FullName)
            .ThenBy(employee => employee.Id)
            .Skip((request.Request.Page - 1) * request.Request.PageSize)
            .Take(request.Request.PageSize)
            .Select(employee => new EmployeeDto(
                employee.Id,
                employee.Username,
                employee.FullName,
                employee.Role.ToString(),
                employee.IsActive))
            .ToListAsync(cancellationToken);

        return new PaginationResponse<EmployeeDto>(
            request.Request.Page,
            request.Request.PageSize,
            totalCount,
            employees);
    }
}
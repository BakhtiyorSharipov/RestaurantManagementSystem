
using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Queries.GetEmployeeById;

public class GetEmployeeByIdQueryHandler : IRequestHandler<GetEmployeeByIdQuery, EmployeeDto>
{
    private readonly IRestaurantDbContext _context;
    private readonly IUserDataProvider _userDataProvider;

    public GetEmployeeByIdQueryHandler(
        IRestaurantDbContext context,
        IUserDataProvider userDataProvider)
    {
        _context = context;
        _userDataProvider = userDataProvider;
    }

    public async Task<EmployeeDto> Handle(
        GetEmployeeByIdQuery request,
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

        var employee = await query
            .Where(employee => employee.Id == request.Id)
            .Select(employee => new EmployeeDto(
                employee.Id,
                employee.Username,
                employee.FullName,
                employee.Role.ToString(),
                employee.IsActive))
            .FirstOrDefaultAsync(cancellationToken);

        if (employee is null)
        {
            throw new KeyNotFoundException("Employee not found.");
        }

        return employee;
    }
}

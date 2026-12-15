using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.ChangeEmployeeRole;

public class ChangeEmployeeRoleQueryHandler : IRequestHandler<ChangeEmployeeRoleCommand, EmployeeDto>
{
    private readonly IRestaurantDbContext _context;
    private readonly IUserDataProvider _userDataProvider;

    public ChangeEmployeeRoleQueryHandler(
        IRestaurantDbContext context,
        IUserDataProvider userDataProvider)
    {
        _context = context;
        _userDataProvider = userDataProvider;
    }

    public async Task<EmployeeDto> Handle(
        ChangeEmployeeRoleCommand request,
        CancellationToken cancellationToken)
    {
        var currentUser = _userDataProvider.GetCurrentUser();

        if (!Enum.TryParse<EmployeeRole>(currentUser.Role, out var currentRole) ||
            currentRole != EmployeeRole.SystemAdmin)
        {
            throw new UnauthorizedAccessException(
                "Only SystemAdmin can change employee roles.");
        }

        var employee = await _context.Employees
            .FirstOrDefaultAsync(
                employee => employee.Id == request.Id,
                cancellationToken);

        if (employee is null)
        {
            throw new KeyNotFoundException("Employee not found.");
        }

        employee.Role = request.Request.Role;
        employee.TokenVersion++;

        await _context.SaveChangesAsync(cancellationToken);

        return new EmployeeDto(
            employee.Id,
            employee.Username,
            employee.FullName,
            employee.Role.ToString(),
            employee.IsActive);
    }
}
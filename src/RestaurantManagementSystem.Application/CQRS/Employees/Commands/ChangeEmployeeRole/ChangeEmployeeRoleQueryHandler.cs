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
            throw new ForbiddenException(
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

        if (employee.Id == currentUser.Id)
        {
            throw new InvalidOperationException("You cannot change your own role.");
        }

        if (employee.Role == request.Request.Role)
        {
            return ToDto(employee);
        }

        if (employee.Role == EmployeeRole.SystemAdmin && employee.IsActive)
        {
            var activeSystemAdminCount = await _context.Employees
                .CountAsync(
                    existingEmployee =>
                        existingEmployee.Role == EmployeeRole.SystemAdmin &&
                        existingEmployee.IsActive,
                    cancellationToken);

            if (activeSystemAdminCount <= 1)
            {
                throw new InvalidOperationException(
                    "The last active SystemAdmin cannot lose that role.");
            }
        }

        employee.Role = request.Request.Role;
        employee.TokenVersion++;

        await _context.SaveChangesAsync(cancellationToken);

        return ToDto(employee);
    }

    private static EmployeeDto ToDto(Domain.Entities.EmployeeEntity employee) =>
        new(
            employee.Id,
            employee.Username,
            employee.FullName,
            employee.Role.ToString(),
            employee.IsActive);
}
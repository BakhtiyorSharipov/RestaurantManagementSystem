using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.DeactivateEmployee;

public class DeactivateEmployeeQueryHandler : IRequestHandler<DeactivateEmployeeCommand>
{
    private readonly IRestaurantDbContext _context;
    private readonly IUserDataProvider _userDataProvider;

    public DeactivateEmployeeQueryHandler(
        IRestaurantDbContext context,
        IUserDataProvider userDataProvider)
    {
        _context = context;
        _userDataProvider = userDataProvider;
    }

    public async Task Handle(
        DeactivateEmployeeCommand request,
        CancellationToken cancellationToken)
    {
        var currentUser = _userDataProvider.GetCurrentUser();

        if (!Enum.TryParse<EmployeeRole>(currentUser.Role, out var currentRole) ||
            (currentRole != EmployeeRole.SystemAdmin &&
             currentRole != EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to deactivate employees.");
        }

        if (currentUser.Id == request.Id)
        {
            throw new InvalidOperationException(
                "You cannot deactivate your own account.");
        }

        var employeeQuery = _context.Employees
            .Where(employee => employee.Id == request.Id);

        if (currentRole == EmployeeRole.Admin)
        {
            employeeQuery = employeeQuery.Where(employee =>
                employee.Role == EmployeeRole.Cashier ||
                employee.Role == EmployeeRole.Cook);
        }

        var employee = await employeeQuery
            .FirstOrDefaultAsync(cancellationToken);

        if (employee is null)
        {
            throw new KeyNotFoundException("Employee not found.");
        }

        if (!employee.IsActive)
        {
            throw new InvalidOperationException(
                "Employee is already deactivated.");
        }

        if (employee.Role == EmployeeRole.SystemAdmin)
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
                    "The last active SystemAdmin cannot be deactivated.");
            }
        }

        employee.IsActive = false;
        employee.TokenVersion++;

        await _context.SaveChangesAsync(cancellationToken);
    }
}
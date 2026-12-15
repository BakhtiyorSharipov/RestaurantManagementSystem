using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.ReactivateEmployee;

public class ReactivateEmployeeCommandHandler : IRequestHandler<ReactivateEmployeeCommand>
{
    private readonly IRestaurantDbContext _context;
    private readonly IUserDataProvider _userDataProvider;

    public ReactivateEmployeeCommandHandler(
        IRestaurantDbContext context,
        IUserDataProvider userDataProvider)
    {
        _context = context;
        _userDataProvider = userDataProvider;
    }

    public async Task Handle(
        ReactivateEmployeeCommand request,
        CancellationToken cancellationToken)
    {
        var currentUser = _userDataProvider.GetCurrentUser();

        if (!Enum.TryParse<EmployeeRole>(currentUser.Role, out var currentRole) ||
            (currentRole != EmployeeRole.SystemAdmin &&
             currentRole != EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to reactivate employees.");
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

        if (employee.IsActive)
        {
            throw new InvalidOperationException(
                "Employee is already active.");
        }

        employee.IsActive = true;

        await _context.SaveChangesAsync(cancellationToken);
    }
}
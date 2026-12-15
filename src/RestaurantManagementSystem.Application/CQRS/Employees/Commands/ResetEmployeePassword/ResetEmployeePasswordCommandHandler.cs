
using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.ResetEmployeePassword;

public class ResetEmployeePasswordCommandHandler
    : IRequestHandler<ResetEmployeePasswordCommand>
{
    private readonly IRestaurantDbContext _context;
    private readonly IPasswordService _passwordService;
    private readonly IUserDataProvider _userDataProvider;

    public ResetEmployeePasswordCommandHandler(
        IRestaurantDbContext context,
        IPasswordService passwordService,
        IUserDataProvider userDataProvider)
    {
        _context = context;
        _passwordService = passwordService;
        _userDataProvider = userDataProvider;
    }

    public async Task Handle(
        ResetEmployeePasswordCommand request,
        CancellationToken cancellationToken)
    {
        var currentUser = _userDataProvider.GetCurrentUser();

        if (!Enum.TryParse<EmployeeRole>(currentUser.Role, out var currentRole) ||
            (currentRole != EmployeeRole.SystemAdmin &&
             currentRole != EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to reset employee passwords.");
        }

        if (currentUser.Id == request.Id)
        {
            throw new InvalidOperationException(
                "Use the change-password endpoint to change your own password.");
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

        employee.PasswordHash = _passwordService.HashPassword(
            employee,
            request.Request.NewPassword);

        employee.TokenVersion++;

        await _context.SaveChangesAsync(cancellationToken);
    }
}

using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.UpdateEmployee;

public class UpdateEmployeeQueryHandler : IRequestHandler<UpdateEmployeeCommand, EmployeeDto>
{
    private readonly IRestaurantDbContext _context;
    private readonly IUserDataProvider _userDataProvider;

    public UpdateEmployeeQueryHandler(
        IRestaurantDbContext context,
        IUserDataProvider userDataProvider)
    {
        _context = context;
        _userDataProvider = userDataProvider;
    }

    public async Task<EmployeeDto> Handle(
        UpdateEmployeeCommand request,
        CancellationToken cancellationToken)
    {
        var currentUser = _userDataProvider.GetCurrentUser();

        var employee = await ValidateUpdateEmployee(
            currentUser,
            request,
            cancellationToken);
        
        employee.Username = request.Request.Username;
        employee.FullName = request.Request.FullName;

        await _context.SaveChangesAsync(cancellationToken);

        return new EmployeeDto(
            employee.Id,
            employee.Username,
            employee.FullName,
            employee.Role.ToString(),
            employee.IsActive);
    }

    public async Task<EmployeeEntity> ValidateUpdateEmployee(
        UserData currentUser,
        UpdateEmployeeCommand request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<EmployeeRole>(currentUser.Role, out var currentRole))
        {
            throw new UnauthorizedAccessException("Invalid user role.");
        }

        if (currentRole != EmployeeRole.SystemAdmin &&
            currentRole != EmployeeRole.Admin)
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to update employees.");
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

        var username = request.Request.Username.Trim();

        var usernameExists = await _context.Employees
            .AnyAsync(
                existingEmployee =>
                    existingEmployee.Id != employee.Id &&
                    existingEmployee.Username == username,
                cancellationToken);

        if (usernameExists)
        {
            throw new InvalidOperationException(
                "An employee with this username already exists.");
        }

        return employee;
    }
}
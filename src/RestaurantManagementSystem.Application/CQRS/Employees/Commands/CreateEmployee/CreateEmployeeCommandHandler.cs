using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.CreateEmployee;

public class CreateEmployeeCommandHandler : IRequestHandler<CreateEmployeeCommand, EmployeeDto>
{
    private readonly IRestaurantDbContext _context;
    private readonly IPasswordService _passwordService;
    private readonly IUserDataProvider _userDataProvider;

    public CreateEmployeeCommandHandler(
        IRestaurantDbContext context,
        IPasswordService passwordService,
        IUserDataProvider userDataProvider)
    {
        _context = context;
        _passwordService = passwordService;
        _userDataProvider = userDataProvider;
    }

    public async Task<EmployeeDto> Handle(
        CreateEmployeeCommand request,
        CancellationToken cancellationToken)
    {
        var currentUser = _userDataProvider.GetCurrentUser();
        await ValidateEmployee(currentUser, request, cancellationToken);
        
        var employee = new EmployeeEntity
        {
            Id = Guid.NewGuid(),
            Username = request.Username,
            FullName = request.FullName.Trim(),
            PasswordHash = string.Empty,
            Role = request.Role,
            IsActive = true,
            TokenVersion = 0,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        employee.PasswordHash = _passwordService.HashPassword(
            employee,
            request.Password);

        await _context.Employees.AddAsync(employee, cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);

        return new EmployeeDto(
            employee.Id,
            employee.Username,
            employee.FullName,
            employee.Role.ToString(),
            employee.IsActive);
    }

    public async Task ValidateEmployee(
        UserData currentUser,
        CreateEmployeeCommand request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<EmployeeRole>(currentUser.Role, out var currentRole))
        {
            throw new UnauthorizedAccessException("Invalid employee role.");
        }

        if (currentRole != EmployeeRole.SystemAdmin &&
            currentRole != EmployeeRole.Admin)
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to create employees.");
        }

        if (currentRole == EmployeeRole.Admin &&
            request.Role != EmployeeRole.Cashier &&
            request.Role != EmployeeRole.Cook)
        {
            throw new UnauthorizedAccessException(
                "Admins can only create Cashier and Cook employees.");
        }

        var username = request.Username.Trim();
        var usernameExists = await _context.Employees
            .AnyAsync(
                employee => employee.Username == username,
                cancellationToken);

        if (usernameExists)
        {
            throw new InvalidOperationException("Username already exists.");
        }
    }
}
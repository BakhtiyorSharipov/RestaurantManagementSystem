using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;
using RestaurantManagementSystem.Infrastructure.Authentication;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Seed;

public class InitialAdminSeeder
{
    private readonly IRestaurantDbContext _context;
    private readonly IPasswordService _passwordService;
    private readonly InitialAdminSettings _settings;

    public InitialAdminSeeder(
        IRestaurantDbContext context,
        IPasswordService passwordService,
        IOptions<InitialAdminSettings> options)
    {
        _context = context;
        _passwordService = passwordService;
        _settings = options.Value;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        bool systemAdminExists = await _context.Employees
            .AnyAsync(
                employee => employee.Role == EmployeeRole.SystemAdmin &&
                            employee.IsActive,
                cancellationToken);

        if (systemAdminExists)
        {
            return;
        }

        EmployeeEntity employee = new EmployeeEntity
        {
            Id = Guid.NewGuid(),
            Username = _settings.Username,
            FullName = _settings.FullName,
            Role = EmployeeRole.SystemAdmin,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        employee.PasswordHash = _passwordService.HashPassword(
            employee,
            _settings.Password);

        await _context.Employees.AddAsync(employee, cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);
    }
}
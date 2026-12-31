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

    public async Task SeedAsync(bool requireEmpty = false, CancellationToken cancellationToken = default)
    {
        // Bootstrap only a new restaurant. Never promote, reset or recreate an existing employee.
        if (await _context.Employees.IgnoreQueryFilters().AnyAsync(cancellationToken))
        {
            if (requireEmpty) throw new InvalidOperationException("Owner setup requires an empty restaurant.");
            return;
        }
        if (string.IsNullOrWhiteSpace(_settings.Password))
            throw new InvalidOperationException("Complete restaurant owner setup before starting the API.");

        EmployeeEntity employee = new EmployeeEntity
        {
            Id = Guid.NewGuid(),
            Username = _settings.Username,
            FullName = _settings.FullName,
            Role = EmployeeRole.Admin,
            IsActive = true,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        employee.PasswordHash = _passwordService.HashPassword(
            employee,
            _settings.Password);

        await _context.Employees.AddAsync(employee, cancellationToken);

        await _context.SaveChangesAsync(cancellationToken);
    }

    // Recovery for a locked-out owner, run from Manager on the restaurant PC only.
    // Sets a new password, reactivates the account, restores at least Admin and signs out every session.
    public async Task ResetOwnerAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.Password))
            throw new InvalidOperationException("Owner password is missing.");
        var owner = await _context.Employees.IgnoreQueryFilters()
            .SingleOrDefaultAsync(e => e.Username == _settings.Username, cancellationToken)
            ?? throw new InvalidOperationException("The owner account was not found.");
        owner.PasswordHash = _passwordService.HashPassword(owner, _settings.Password);
        owner.IsActive = true;
        if (owner.Role != EmployeeRole.SystemAdmin) owner.Role = EmployeeRole.Admin;
        owner.TokenVersion++;
        await _context.SaveChangesAsync(cancellationToken);
    }
}

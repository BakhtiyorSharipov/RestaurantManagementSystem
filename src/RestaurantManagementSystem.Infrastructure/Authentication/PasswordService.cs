using Microsoft.AspNetCore.Identity;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Authentication;

public class PasswordService : IPasswordService
{
    private readonly IPasswordHasher<EmployeeEntity> _passwordHasher;

    public PasswordService(
        IPasswordHasher<EmployeeEntity> passwordHasher)
    {
        _passwordHasher = passwordHasher;
    }

    public string HashPassword(
        EmployeeEntity employee,
        string password)
    {
        return _passwordHasher.HashPassword(employee, password);
    }

    public bool VerifyPassword(
        EmployeeEntity employee,
        string password)
    {
        PasswordVerificationResult result =
            _passwordHasher.VerifyHashedPassword(
                employee,
                employee.PasswordHash,
                password);

        return result != PasswordVerificationResult.Failed;
    }
}
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Application.Interfaces.Authentication;

public interface IPasswordService
{
    string HashPassword(EmployeeEntity employee, string password);

    bool VerifyPassword(EmployeeEntity employee, string password);
}
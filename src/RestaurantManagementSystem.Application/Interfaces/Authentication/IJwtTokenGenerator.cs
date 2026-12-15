using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Application.Interfaces.Authentication;

public interface IJwtTokenGenerator
{
    string GenerateToken(EmployeeEntity employee);
}
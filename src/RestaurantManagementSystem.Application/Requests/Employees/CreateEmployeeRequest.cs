using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Requests.Employees;

public record CreateEmployeeRequest(
    string Username,
    string FullName,
    string Password,
    EmployeeRole Role);
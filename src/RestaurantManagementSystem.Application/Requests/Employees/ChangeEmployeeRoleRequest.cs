using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Requests.Employees;

public record ChangeEmployeeRoleRequest(EmployeeRole Role);
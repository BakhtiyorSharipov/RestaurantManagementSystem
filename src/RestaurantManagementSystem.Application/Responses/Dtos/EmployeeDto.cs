namespace RestaurantManagementSystem.Application.Responses.Dtos;

public record EmployeeDto(
    Guid Id,
    string Username,
    string FullName,
    string Role,
    bool IsActive);
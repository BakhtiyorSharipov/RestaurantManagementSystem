namespace RestaurantManagementSystem.Application.Requests.Employees;

public record UpdateEmployeeRequest(
    string Username,
    string FullName);
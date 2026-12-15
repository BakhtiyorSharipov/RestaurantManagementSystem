using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.Application.Responses.Authentication;

public record LoginResponse(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    EmployeeDto Employee);
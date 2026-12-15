namespace RestaurantManagementSystem.Application.Responses.Dtos;

public record UserData(
    Guid Id,
    string Username,
    string Role);
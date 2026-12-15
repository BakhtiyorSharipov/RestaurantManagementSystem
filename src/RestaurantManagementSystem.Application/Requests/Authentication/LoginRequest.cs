namespace RestaurantManagementSystem.Application.Requests.Authentication;

public record LoginRequest(
    string Username,
    string Password);
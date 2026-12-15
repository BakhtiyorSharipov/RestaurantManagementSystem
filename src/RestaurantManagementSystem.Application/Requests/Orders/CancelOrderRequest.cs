namespace RestaurantManagementSystem.Application.Requests.Orders;

public record CancelOrderRequest(string? CancellationReason);
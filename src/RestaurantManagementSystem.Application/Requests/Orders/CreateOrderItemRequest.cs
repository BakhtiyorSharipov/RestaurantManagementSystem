namespace RestaurantManagementSystem.Application.Requests.Orders;

public record CreateOrderItemRequest(
    Guid ProductId,
    int Quantity,
    List<OrderItemOptionRequest>? Options = null,
    string? Note = null);
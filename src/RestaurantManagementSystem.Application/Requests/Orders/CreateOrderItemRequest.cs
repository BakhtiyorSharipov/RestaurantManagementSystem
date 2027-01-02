namespace RestaurantManagementSystem.Application.Requests.Orders;

public record CreateOrderItemRequest(
    Guid ProductId,
    decimal Quantity,
    List<OrderItemOptionRequest>? Options = null,
    string? Note = null,
    List<Guid>? ComboChoices = null);
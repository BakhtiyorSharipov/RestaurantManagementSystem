using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Orders;

public record CancelOrderResponse(
    Guid OrderId,
    int DailyOrderNumber,
    OrderStatus Status,
    string? CancellationReason,
    DateTimeOffset CancelledAtUtc);
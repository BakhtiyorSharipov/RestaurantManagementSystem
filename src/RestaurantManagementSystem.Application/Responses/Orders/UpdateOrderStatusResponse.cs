using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Orders;

public record UpdateOrderStatusResponse(
    Guid OrderId,
    int DailyOrderNumber,
    OrderStatus Status,
    DateTimeOffset UpdatedAtUtc);
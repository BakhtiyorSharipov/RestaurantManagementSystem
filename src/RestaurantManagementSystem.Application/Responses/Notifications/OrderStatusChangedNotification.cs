using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Notifications;

public record OrderStatusChangedNotification(
    Guid OrderId,
    int DailyOrderNumber,
    OrderStatus Status,
    DateTimeOffset UpdatedAtUtc);
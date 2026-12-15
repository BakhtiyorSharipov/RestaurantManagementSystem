using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Notifications;

public record HallOrderStatusChangedNotification(
    int DailyOrderNumber,
    OrderStatus Status);
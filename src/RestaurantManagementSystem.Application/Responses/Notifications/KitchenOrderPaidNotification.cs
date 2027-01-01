using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Notifications;

public record KitchenOrderPaidNotification(
    Guid OrderId,
    int DailyOrderNumber,
    OrderType OrderType,
    List<KitchenOrderPaidItemNotification> Items,
    DateTimeOffset PaidAtUtc,
    string? TableNumber = null);

public record KitchenOrderPaidItemNotification(
    string ProductName,
    int Quantity,
    List<KitchenOrderPaidOptionNotification> Options,
    string? Note = null);

public record KitchenOrderPaidOptionNotification(
    string OptionName,
    ProductOptionType Type);
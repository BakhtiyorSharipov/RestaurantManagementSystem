using RestaurantManagementSystem.Application.Responses.Orders;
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
    decimal Quantity,
    List<KitchenOrderPaidOptionNotification> Options,
    string? Note = null,
    SalesUnit Unit = SalesUnit.Piece,
    List<KitchenComponentResponse>? Components = null);

public record KitchenOrderPaidOptionNotification(
    string OptionName,
    ProductOptionType Type);
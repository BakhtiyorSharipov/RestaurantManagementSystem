using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Orders;

public record KitchenOrderResponse(
    Guid OrderId,
    int DailyOrderNumber,
    OrderType OrderType,
    OrderStatus Status,
    List<KitchenOrderItemResponse> Items,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PaidAtUtc,
    string? TableNumber = null);

public record KitchenOrderItemResponse(
    string ProductName,
    decimal Quantity,
    List<KitchenOrderItemOptionResponse> Options,
    string? Note = null,
    SalesUnit Unit = SalesUnit.Piece,
    List<KitchenComponentResponse>? Components = null);

public record KitchenOrderItemOptionResponse(
    string OptionName,
    ProductOptionType Type);
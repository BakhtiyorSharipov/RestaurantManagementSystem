using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Orders;

public record CreateOrderResponse(
    Guid Id,
    int DailyOrderNumber,
    OrderType OrderType,
    OrderStatus Status,
    decimal TotalAmount,
    List<CreateOrderItemResponse> Items,
    CreateOrderPaymentResponse Payment,
    DateTimeOffset CreatedAtUtc,
    string? TableNumber = null);

public record CreateOrderItemResponse(
    Guid ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal,
    bool SendToKitchen,
    List<CreateOrderItemOptionResponse> Options,
    string? Note = null);

public record CreateOrderItemOptionResponse(
    string OptionName,
    ProductOptionType Type,
    decimal AdditionalPrice);

public record CreateOrderPaymentResponse(
    PaymentMethod? Method,
    PaymentStatus Status,
    decimal Amount);
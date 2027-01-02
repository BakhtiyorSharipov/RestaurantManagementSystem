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
    string? TableNumber = null,
    Guid? CustomerId = null,
    string? CustomerName = null);

public record CreateOrderItemResponse(
    Guid ProductId,
    string ProductName,
    decimal UnitPrice,
    decimal Quantity,
    decimal LineTotal,
    bool SendToKitchen,
    List<CreateOrderItemOptionResponse> Options,
    string? Note = null,
    SalesUnit Unit = SalesUnit.Piece,
    List<OrderItemComponentResponse>? Components = null);

public record CreateOrderItemOptionResponse(
    string OptionName,
    ProductOptionType Type,
    decimal AdditionalPrice);

public record CreateOrderPaymentResponse(
    PaymentMethod? Method,
    PaymentStatus Status,
    decimal Amount);
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Orders;

public record GetOrderByIdResponse(
    Guid Id,
    int DailyOrderNumber,
    DateOnly BusinessDate,
    OrderType OrderType,
    OrderStatus Status,
    decimal TotalAmount,
    string? CustomerName,
    string? CustomerPhone,
    string? DeliveryAddress,
    string? DeliveryInstructions,
    List<GetOrderItemResponse> Items,
    GetOrderPaymentResponse? Payment,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PaidAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReason);

public record GetOrderItemResponse(
    Guid ProductId,
    string ProductName,
    decimal UnitPrice,
    decimal UnitCost,
    int Quantity,
    decimal LineTotal,
    bool SendToKitchen,
    List<GetOrderItemOptionResponse> Options);

public record GetOrderItemOptionResponse(
    string OptionName,
    ProductOptionType Type,
    decimal AdditionalPrice);

public record GetOrderPaymentResponse(
    PaymentMethod? Method,
    PaymentStatus Status,
    decimal Amount,
    string? TransactionReference,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ConfirmedAtUtc);
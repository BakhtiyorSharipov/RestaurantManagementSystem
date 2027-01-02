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
    string? CancellationReason,
    string? TableNumber = null,
    Guid? CustomerId = null);

public record GetOrderItemResponse(
    Guid ProductId,
    string ProductName,
    decimal UnitPrice,
    decimal UnitCost,
    decimal Quantity,
    decimal LineTotal,
    bool SendToKitchen,
    List<GetOrderItemOptionResponse> Options,
    string? Note = null,
    SalesUnit Unit = SalesUnit.Piece,
    List<OrderItemComponentResponse>? Components = null);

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
    DateTimeOffset? ConfirmedAtUtc,
    string? Provider = null,
    decimal? AmountReceived = null,
    decimal? ChangeGiven = null);
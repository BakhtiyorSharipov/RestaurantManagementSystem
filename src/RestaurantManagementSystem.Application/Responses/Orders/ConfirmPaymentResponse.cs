using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Orders;

public record ConfirmPaymentResponse(
    Guid OrderId,
    Guid PaymentId,
    OrderStatus OrderStatus,
    PaymentStatus PaymentStatus,
    PaymentMethod Method,
    decimal Amount,
    DateTimeOffset PaidAtUtc,
    string? Provider = null,
    decimal? AmountReceived = null,
    decimal? ChangeGiven = null);
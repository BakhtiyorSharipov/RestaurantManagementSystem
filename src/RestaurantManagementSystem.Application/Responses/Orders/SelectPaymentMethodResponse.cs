using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Orders;

public record SelectPaymentMethodResponse(
    Guid OrderId,
    Guid PaymentId,
    PaymentMethod Method,
    PaymentStatus Status,
    decimal Amount,
    string? Provider = null);
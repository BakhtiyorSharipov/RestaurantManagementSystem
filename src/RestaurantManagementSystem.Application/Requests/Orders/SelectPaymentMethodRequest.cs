using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Requests.Orders;

// Provider: for NonCash only, one of the names in the restaurant's settings (for example "Alif").
public record SelectPaymentMethodRequest(PaymentMethod Method, string? Provider = null);
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Requests.Orders;

public record SelectPaymentMethodRequest(PaymentMethod Method);
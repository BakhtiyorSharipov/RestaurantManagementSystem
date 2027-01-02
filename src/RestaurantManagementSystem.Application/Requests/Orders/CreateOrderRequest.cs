using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Requests.Orders;

public record CreateOrderRequest(
    OrderType OrderType,
    string? CustomerName,
    string? CustomerPhone,
    string? DeliveryAddress,
    string? DeliveryInstructions,
    List<CreateOrderItemRequest> Items,
    Guid? ClientRequestId = null,
    string? TableNumber = null,
    // A regular customer: their prices apply and they may pay later. Empty name, phone and
    // address are filled in from the customer.
    Guid? CustomerId = null,
    // The regular order this was loaded from, so the till shows it as done today.
    Guid? RegularOrderId = null);
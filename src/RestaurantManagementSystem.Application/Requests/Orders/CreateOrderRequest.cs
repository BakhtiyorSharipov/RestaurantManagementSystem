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
    string? TableNumber = null);
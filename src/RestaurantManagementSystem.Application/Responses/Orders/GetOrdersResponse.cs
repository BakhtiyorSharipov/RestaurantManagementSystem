using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Orders;

public record OrderListItemResponse(
    Guid Id,
    int DailyOrderNumber,
    OrderType OrderType,
    OrderStatus Status,
    decimal TotalAmount,
    string? CustomerName,
    string? CustomerPhone,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PaidAtUtc);
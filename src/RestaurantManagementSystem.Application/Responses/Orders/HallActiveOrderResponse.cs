using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Orders;

public record HallActiveOrderResponse(
    int DailyOrderNumber,
    OrderStatus Status);
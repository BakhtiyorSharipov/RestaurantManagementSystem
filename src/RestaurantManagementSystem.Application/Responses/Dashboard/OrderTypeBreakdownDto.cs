using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record OrderTypeBreakdownDto(
    OrderType OrderType,
    int OrdersCount,
    decimal Revenue,
    decimal Percentage);
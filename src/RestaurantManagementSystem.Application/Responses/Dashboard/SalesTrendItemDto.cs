namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record SalesTrendItemDto(
    DateTimeOffset PeriodStart,
    decimal Revenue,
    int OrdersCount);
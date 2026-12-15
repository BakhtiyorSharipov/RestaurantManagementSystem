namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record DashboardSalesTrendDto(
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    List<SalesTrendItemDto> Items);
namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record DashboardOrderTypeBreakdownDto(
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    int TotalOrders,
    List<OrderTypeBreakdownDto> Items);
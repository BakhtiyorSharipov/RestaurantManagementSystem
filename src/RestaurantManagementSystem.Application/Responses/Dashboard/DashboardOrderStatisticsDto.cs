namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record DashboardOrderStatisticsDto(
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    int TotalOrders,
    int CompletedOrders,
    int CancelledOrders,
    decimal AverageOrderValue,
    decimal CompletionRate);
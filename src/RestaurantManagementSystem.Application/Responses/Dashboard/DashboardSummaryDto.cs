namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record DashboardSummaryDto(
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    decimal TotalRevenue,
    decimal CostOfGoodsSold,
    decimal TotalExpenses,
    decimal NetProfit,
    int CompletedOrdersCount,
    int CancelledOrdersCount);
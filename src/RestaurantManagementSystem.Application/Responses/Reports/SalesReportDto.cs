namespace RestaurantManagementSystem.Application.Responses.Reports;

public record SalesReportDto(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    decimal TotalRevenue,
    int CompletedOrdersCount,
    int CancelledOrdersCount,
    decimal AverageOrderValue);
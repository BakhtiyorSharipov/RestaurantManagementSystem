namespace RestaurantManagementSystem.Application.Requests.Reports;

public record GetTopProductsReportRequest(
    ReportDateRangeRequest DateRange,
    int Limit = 10);
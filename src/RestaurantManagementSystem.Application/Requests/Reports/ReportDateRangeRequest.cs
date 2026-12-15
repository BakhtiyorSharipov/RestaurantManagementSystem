namespace RestaurantManagementSystem.Application.Requests.Reports;

public record ReportDateRangeRequest(
    DateOnly FromDate,
    DateOnly ToDate);
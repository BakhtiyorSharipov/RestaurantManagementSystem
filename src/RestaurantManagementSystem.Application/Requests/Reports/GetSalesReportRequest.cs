namespace RestaurantManagementSystem.Application.Requests.Reports;

public record GetSalesReportRequest(
    ReportDateRangeRequest DateRange);
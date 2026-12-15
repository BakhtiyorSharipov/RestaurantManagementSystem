namespace RestaurantManagementSystem.Application.Requests.Reports;

public record GetExpensesReportRequest(
    ReportDateRangeRequest DateRange);
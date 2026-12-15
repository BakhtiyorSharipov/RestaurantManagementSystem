namespace RestaurantManagementSystem.Application.Requests.Reports;

public record GetProfitLossReportRequest(
    ReportDateRangeRequest DateRange);
namespace RestaurantManagementSystem.Application.Services.Reports;

public record ReportDateRange(
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc);
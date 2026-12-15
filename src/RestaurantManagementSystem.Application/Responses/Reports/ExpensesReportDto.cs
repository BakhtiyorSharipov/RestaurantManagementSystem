namespace RestaurantManagementSystem.Application.Responses.Reports;

public record ExpensesReportDto(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    decimal TotalExpenses,
    List<ExpenseReportCategoryDto> Categories);

public record ExpenseReportCategoryDto(
    Guid CategoryId,
    string CategoryName,
    decimal TotalAmount,
    int ExpensesCount);
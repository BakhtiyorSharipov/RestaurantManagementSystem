namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record DashboardBreakdownDto(
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    List<RevenueCategoryDto> RevenueByCategory,
    List<ExpenseCategoryBreakdownDto> ExpensesByCategory);
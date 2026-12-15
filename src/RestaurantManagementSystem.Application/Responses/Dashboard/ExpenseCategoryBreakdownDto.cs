namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record ExpenseCategoryBreakdownDto(
    Guid CategoryId,
    string CategoryName,
    decimal TotalAmount);
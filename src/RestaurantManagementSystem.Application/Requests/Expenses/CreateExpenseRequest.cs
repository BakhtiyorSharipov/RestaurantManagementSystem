namespace RestaurantManagementSystem.Application.Requests.Expenses;

public record CreateExpenseRequest(
    Guid ExpenseCategoryId,
    decimal Amount,
    string? Description);
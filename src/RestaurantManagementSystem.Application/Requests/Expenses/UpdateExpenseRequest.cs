namespace RestaurantManagementSystem.Application.Requests.Expenses;

public record UpdateExpenseRequest(
    Guid ExpenseCategoryId,
    decimal Amount,
    string? Description,
    DateOnly SpentOn);

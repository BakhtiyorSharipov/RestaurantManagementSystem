namespace RestaurantManagementSystem.Application.Requests.Expenses;

public record CreateExpenseRequest(
    Guid ExpenseCategoryId,
    decimal Amount,
    string? Description,
    // The business day the money was spent; empty means now. Lets the owner enter yesterday's bills.
    DateOnly? SpentOn = null);
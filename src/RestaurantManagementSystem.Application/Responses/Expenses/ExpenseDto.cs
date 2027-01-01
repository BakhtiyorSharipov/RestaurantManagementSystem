namespace RestaurantManagementSystem.Application.Responses.Expenses;

public record ExpenseDto(
    Guid Id,
    Guid ExpenseCategoryId,
    string ExpenseCategoryName,
    decimal Amount,
    string? Description,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    // When the money was spent; reports and filters use this date.
    DateTimeOffset SpentAt);
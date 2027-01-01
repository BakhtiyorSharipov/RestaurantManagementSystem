namespace RestaurantManagementSystem.Domain.Entities;

public class ExpenseEntity
{
    public Guid Id { get; set; }
    public Guid ExpenseCategoryId { get; set; }
    public decimal Amount { get; set; }
    public string? Description { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    // When the money was spent; can be earlier than CreatedAtUtc. Reports use this date.
    public DateTimeOffset SpentAtUtc { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
    // Deleted expenses are kept (hidden everywhere) so the owner can see who removed what.
    public Guid? DeletedBy { get; set; }
    public DateTimeOffset? DeletedAtUtc { get; set; }

    public ExpenseCategoryEntity CategoryEntity { get; set; } = null!;
}
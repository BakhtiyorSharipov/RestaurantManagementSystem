namespace RestaurantManagementSystem.Domain.Entities;

public class ExpenseEntity
{
    public Guid Id { get; set; }
    public Guid ExpenseCategoryId { get; set; }
    public decimal Amount { get; set; }
    public string? Description { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }

    public ExpenseCategoryEntity CategoryEntity { get; set; } = null!;
}
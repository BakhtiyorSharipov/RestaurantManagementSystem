namespace RestaurantManagementSystem.Domain.Entities;

public class ExpenseCategoryEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }

    public ICollection<ExpenseEntity> Expenses { get; set; } = [];
}
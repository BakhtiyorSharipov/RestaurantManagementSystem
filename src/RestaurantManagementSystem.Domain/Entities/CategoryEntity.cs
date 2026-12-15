namespace RestaurantManagementSystem.Domain.Entities;

public class CategoryEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }

    public ICollection<ProductEntity> Products { get; set; } = [];
}
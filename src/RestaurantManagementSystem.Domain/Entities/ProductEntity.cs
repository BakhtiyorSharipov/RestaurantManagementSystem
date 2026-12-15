namespace RestaurantManagementSystem.Domain.Entities;

public class ProductEntity
{
    public Guid Id { get; set; }
    public Guid CategoryId { get; set; }
    public string Name { get; set; } = null!;
    public decimal Price { get; set; }
    public decimal UnitCost { get; set; }
    public bool SendToKitchen { get; set; }
    public bool IsActive { get; set; }
    public string? ImageUrl { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public CategoryEntity CategoryEntity { get; set; } = null!;
    public ICollection<ProductOptionEntity> Options { get; set; } = [];
}
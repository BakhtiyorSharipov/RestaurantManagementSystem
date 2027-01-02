using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Domain.Entities;

public class ProductEntity
{
    public Guid Id { get; set; }
    public Guid CategoryId { get; set; }
    public string Name { get; set; } = null!;
    public decimal Price { get; set; }
    public decimal UnitCost { get; set; }
    public bool SendToKitchen { get; set; }
    public SalesUnit Unit { get; set; } = SalesUnit.Piece;
    // Comma-separated amounts offered as one-tap buttons at the till, for example "1, 5, 10, 25".
    public string? QuickAmounts { get; set; }
    // A combo is sold at its own price and holds other products (see ComboComponentEntity).
    public bool IsCombo { get; set; }
    public bool IsActive { get; set; }
    public string? ImageUrl { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public CategoryEntity CategoryEntity { get; set; } = null!;
    public ICollection<ProductOptionEntity> Options { get; set; } = [];
    public ICollection<ComboGroupEntity> ComboGroups { get; set; } = [];
    public ICollection<ComboComponentEntity> ComboComponents { get; set; } = [];
}
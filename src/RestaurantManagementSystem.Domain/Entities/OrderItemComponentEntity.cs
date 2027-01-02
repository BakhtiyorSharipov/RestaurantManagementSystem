using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Domain.Entities;

/// <summary>
/// What one combo on an order line holds, copied when the order is priced so later menu
/// changes do not rewrite history. The kitchen prepares these; reports count them.
/// </summary>
public class OrderItemComponentEntity
{
    public Guid Id { get; set; }
    public Guid OrderItemId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = null!;
    public string? GroupName { get; set; }
    public decimal Quantity { get; set; }
    public SalesUnit Unit { get; set; } = SalesUnit.Piece;
    public decimal UnitCost { get; set; }
    public decimal ExtraPrice { get; set; }
    public bool SendToKitchen { get; set; }
    public int SortOrder { get; set; }

    public OrderItemEntity OrderItemEntity { get; set; } = null!;
}

using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Domain.Entities;

public class OrderItemEntity
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }

    public string ProductName { get; set; } = null!;
    public decimal UnitPrice { get; set; }
    public decimal UnitCost { get; set; }
    // Decimal for weight and volume (5.5 kg); whole numbers for pieces, portions and boxes.
    public decimal Quantity { get; set; }
    public SalesUnit Unit { get; set; } = SalesUnit.Piece;
    public decimal LineTotal { get; set; }
    public bool SendToKitchen { get; set; }
    // A combo line: its products are in Components; UnitCost is their total cost.
    public bool IsCombo { get; set; }
    // Free-text request for this line ("sauce separately"); no price, shown to the kitchen.
    public string? Note { get; set; }
    
    public ICollection<OrderItemOptionEntity> Options { get; set; } = [];
    public ICollection<OrderItemComponentEntity> Components { get; set; } = [];
}
namespace RestaurantManagementSystem.Domain.Entities;

public class OrderItemEntity
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }

    public string ProductName { get; set; } = null!;
    public decimal UnitPrice { get; set; }
    public decimal UnitCost { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
    public bool SendToKitchen { get; set; }
    // Free-text request for this line ("sauce separately"); no price, shown to the kitchen.
    public string? Note { get; set; }
    
    public ICollection<OrderItemOptionEntity> Options { get; set; } = [];
}
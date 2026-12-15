using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Domain.Entities;

public class OrderItemOptionEntity
{
    public Guid Id { get; set; }

    public Guid OrderItemId { get; set; }

    public string OptionName { get; set; } = null!;

    public ProductOptionType Type { get; set; }

    public decimal AdditionalPrice { get; set; }
    
    public OrderItemEntity OrderItemEntity { get; set; } = null!;
}
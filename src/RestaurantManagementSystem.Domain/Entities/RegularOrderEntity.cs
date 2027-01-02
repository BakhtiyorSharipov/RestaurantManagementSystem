using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Domain.Entities;

/// <summary>
/// An order a customer places again and again (10 kg of strips every weekday). The till lists
/// the ones due today; one tap loads it into the cart, where it can still be changed.
/// </summary>
public class RegularOrderEntity
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public string Name { get; set; } = null!;
    // Bit 0 = Monday … bit 6 = Sunday.
    public int DaysOfWeek { get; set; }
    public OrderType OrderType { get; set; } = OrderType.Delivery;
    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public CustomerEntity CustomerEntity { get; set; } = null!;
    public ICollection<RegularOrderItemEntity> Items { get; set; } = [];
}

public class RegularOrderItemEntity
{
    public Guid Id { get; set; }
    public Guid RegularOrderId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Quantity { get; set; }
    public int SortOrder { get; set; }

    public ProductEntity ProductEntity { get; set; } = null!;
}

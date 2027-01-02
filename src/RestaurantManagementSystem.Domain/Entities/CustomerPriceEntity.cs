namespace RestaurantManagementSystem.Domain.Entities;

/// <summary>The price this customer pays for a product instead of the menu price.</summary>
public class CustomerPriceEntity
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Price { get; set; }

    public CustomerEntity CustomerEntity { get; set; } = null!;
    public ProductEntity ProductEntity { get; set; } = null!;
}

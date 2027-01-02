namespace RestaurantManagementSystem.Domain.Entities;

/// <summary>
/// A product inside a combo. Without a group it is always included (the burger in a burger
/// menu); inside a group it is one of the choices and may cost extra (a large drink +3).
/// </summary>
public class ComboComponentEntity
{
    public Guid Id { get; set; }
    public Guid ComboProductId { get; set; }
    public Guid? GroupId { get; set; }
    public Guid ProductId { get; set; }
    public decimal Quantity { get; set; }
    public decimal ExtraPrice { get; set; }
    public int SortOrder { get; set; }

    public ComboGroupEntity? Group { get; set; }
    public ProductEntity ProductEntity { get; set; } = null!;
}

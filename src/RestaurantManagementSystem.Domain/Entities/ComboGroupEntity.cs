namespace RestaurantManagementSystem.Domain.Entities;

/// <summary>
/// A choice inside a combo, for example "Drink: pick 1" or "Sauces: up to 2". The cashier picks
/// between MinChoices and MaxChoices of its components.
/// </summary>
public class ComboGroupEntity
{
    public Guid Id { get; set; }
    public Guid ComboProductId { get; set; }
    public string Name { get; set; } = null!;
    public int MinChoices { get; set; }
    public int MaxChoices { get; set; }
    public int SortOrder { get; set; }

    public ICollection<ComboComponentEntity> Components { get; set; } = [];
}

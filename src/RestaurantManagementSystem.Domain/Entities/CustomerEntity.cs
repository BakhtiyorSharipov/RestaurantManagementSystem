namespace RestaurantManagementSystem.Domain.Entities;

/// <summary>
/// A regular customer: a shop or office that orders often, or a person. Orders linked to a
/// customer can use its own prices, be saved as regular orders and, if allowed, be paid later.
/// </summary>
public class CustomerEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Phone { get; set; }
    // Digits of Phone only, for lookup ("+992 90 123-45-67" → "992901234567").
    public string? PhoneDigits { get; set; }
    public string? Address { get; set; }
    public string? Notes { get; set; }
    // Pay later needs this and the restaurant's "pay later" setting.
    public bool AllowPayLater { get; set; }
    // The most the customer may owe; null means no limit.
    public decimal? CreditLimit { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    public ICollection<CustomerPriceEntity> Prices { get; set; } = [];
}

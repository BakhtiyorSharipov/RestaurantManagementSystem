using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Domain.Entities;

/// <summary>
/// Money a customer paid towards what they owe for orders bought on account. A mistake is
/// cancelled with a reason, never deleted.
/// </summary>
public class CustomerPaymentEntity
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public decimal Amount { get; set; }
    // Cash or NonCash; never Account.
    public PaymentMethod Method { get; set; }
    public string? Provider { get; set; }
    public string? Note { get; set; }
    public Guid ReceivedBy { get; set; }
    public DateTimeOffset ReceivedAtUtc { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public Guid? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }
}

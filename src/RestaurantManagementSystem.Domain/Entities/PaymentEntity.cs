using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Domain.Entities;

public class PaymentEntity
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }

    public PaymentMethod? Method { get; set; }
    public PaymentStatus Status { get; set; }
    public decimal Amount { get; set; }

    public Guid? ConfirmedBy { get; set; }
    public string? TransactionReference { get; set; }
    public string? Provider { get; set; }
    public decimal? AmountReceived { get; set; }
    public decimal? ChangeGiven { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? ConfirmedAtUtc { get; set; }
}
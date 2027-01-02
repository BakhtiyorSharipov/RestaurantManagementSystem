using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Domain.Entities;

public class OrderEntity
{
    public Guid Id { get; set; }
    public DateOnly BusinessDate { get; set; }
    public int DailyOrderNumber { get; set; }

    public OrderType OrderType { get; set; }
    public OrderStatus Status { get; set; }
    public decimal TotalAmount { get; set; }

    public string? CustomerName { get; set; }
    public string? CustomerPhone { get; set; }
    public string? DeliveryAddress { get; set; }
    public string? DeliveryInstructions { get; set; }
    public string? TableNumber { get; set; }
    // The regular customer this order is for (their prices, pay later, statement).
    public Guid? CustomerId { get; set; }
    // Set when the order was loaded from a regular order, so the till shows it as done today.
    public Guid? RegularOrderId { get; set; }

    public Guid CreatedBy { get; set; }
    public Guid? ClientRequestId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? PaidAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public Guid? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }
}
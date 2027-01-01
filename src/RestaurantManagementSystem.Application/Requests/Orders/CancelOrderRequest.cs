namespace RestaurantManagementSystem.Application.Requests.Orders;

// OnlyIfUnpaid: the till discarding an order it never took money for. The server refuses if the
// order was paid in the meantime, so a slow "confirm payment" can never be undone by accident.
public record CancelOrderRequest(string? CancellationReason, bool OnlyIfUnpaid = false);
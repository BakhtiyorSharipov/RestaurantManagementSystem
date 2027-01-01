namespace RestaurantManagementSystem.Application.Requests.Orders;

// AmountReceived: cash only and optional; what the customer handed over. The change is worked
// out and saved with the payment for the end-of-day cash count.
public record ConfirmPaymentRequest(
    string? TransactionReference,
    decimal? AmountReceived = null);
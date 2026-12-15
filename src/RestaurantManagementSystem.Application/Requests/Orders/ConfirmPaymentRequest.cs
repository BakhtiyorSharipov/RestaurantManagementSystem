namespace RestaurantManagementSystem.Application.Requests.Orders;

public record ConfirmPaymentRequest(
    string? TransactionReference);
namespace RestaurantManagementSystem.Domain.Enums;

public enum PaymentMethod
{
    Cash = 0,
    NonCash = 1,
    // Pay later: the customer owes the amount (see CustomerPaymentEntity).
    Account = 2
}
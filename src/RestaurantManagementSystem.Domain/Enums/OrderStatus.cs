namespace RestaurantManagementSystem.Domain.Enums;

public enum OrderStatus
{
    PendingPayment = 0,
    Paid = 1,
    Preparing = 2,
    Ready = 3,
    Completed = 4,
    Cancelled = 5
}
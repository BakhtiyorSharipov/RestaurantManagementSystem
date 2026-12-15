using RestaurantManagementSystem.Application.Responses.Notifications;

namespace RestaurantManagementSystem.Application.Interfaces.Notifications;

public interface IOrderNotificationService
{
    Task NotifyKitchenOrderPaidAsync(
        KitchenOrderPaidNotification notification,
        CancellationToken cancellationToken);

    Task NotifyKitchenOrderStatusChangedAsync(
        OrderStatusChangedNotification notification,
        CancellationToken cancellationToken);

    Task NotifyCashierOrderReadyAsync(
        Guid cashierId,
        OrderStatusChangedNotification notification,
        CancellationToken cancellationToken);

    Task NotifyHallOrderStatusChangedAsync(
        HallOrderStatusChangedNotification notification,
        CancellationToken cancellationToken);
}
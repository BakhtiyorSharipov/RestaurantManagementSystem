using Microsoft.AspNetCore.SignalR;
using RestaurantManagementSystem.Application.Interfaces.Notifications;
using RestaurantManagementSystem.Application.Responses.Notifications;

namespace RestaurantManagementSystem.API.Hubs;

public class OrderNotificationService(
    IHubContext<RestaurantHub> hubContext,
    ILogger<OrderNotificationService> logger)
    : IOrderNotificationService
{
    public Task NotifyKitchenOrderPaidAsync(
        KitchenOrderPaidNotification notification,
        CancellationToken cancellationToken)
    {
        return SendAsync(
            RestaurantHubGroups.Kitchen,
            "KitchenOrderPaid",
            notification,
            cancellationToken);
    }

    public Task NotifyKitchenOrderStatusChangedAsync(
        OrderStatusChangedNotification notification,
        CancellationToken cancellationToken)
    {
        return SendAsync(
            RestaurantHubGroups.Kitchen,
            "KitchenOrderStatusChanged",
            notification,
            cancellationToken);
    }

    public Task NotifyCashierOrderReadyAsync(
        Guid cashierId,
        OrderStatusChangedNotification notification,
        CancellationToken cancellationToken)
    {
        return SendAsync(
            RestaurantHubGroups.Cashier(cashierId),
            "CashierOrderReady",
            notification,
            cancellationToken);
    }

    public Task NotifyHallOrderStatusChangedAsync(
        HallOrderStatusChangedNotification notification,
        CancellationToken cancellationToken)
    {
        return SendAsync(
            RestaurantHubGroups.Hall,
            "HallOrderStatusChanged",
            notification,
            cancellationToken);
    }

    private async Task SendAsync(
        string group,
        string eventName,
        object notification,
        CancellationToken cancellationToken)
    {
        try
        {
            await hubContext.Clients
                .Group(group)
                .SendAsync(eventName, notification, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Failed to send SignalR event {EventName} to group {Group}.",
                eventName,
                group);
        }
    }
}
using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Interfaces.Notifications;
using RestaurantManagementSystem.Application.Responses.Notifications;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.MarkOrderReady;

public class MarkOrderReadyCommandHandler(
    IRestaurantDbContext context,
    IOrderNotificationService orderNotificationService)
    : IRequestHandler<MarkOrderReadyCommand, UpdateOrderStatusResponse>
{
    public async Task<UpdateOrderStatusResponse> Handle(
        MarkOrderReadyCommand command,
        CancellationToken cancellationToken)
    {
        var order = await context.Orders
            .FirstOrDefaultAsync(
                x => x.Id == command.OrderId,
                cancellationToken);

        if (order is null)
        {
            throw new KeyNotFoundException("Order not found.");
        }

        if (order.Status != OrderStatus.Preparing)
        {
            throw new InvalidOperationException(
                "Only orders being prepared can be marked as ready.");
        }

        var now = DateTimeOffset.UtcNow;

        order.Status = OrderStatus.Ready;

        await context.SaveChangesAsync(cancellationToken);

        // The change is committed. Finish the follow-up reads and live notifications even if the
        // tablet that sent this request has dropped off the Wi-Fi in the meantime.

        var notification = new OrderStatusChangedNotification(
            order.Id,
            order.DailyOrderNumber,
            order.Status,
            now);

        await orderNotificationService.NotifyKitchenOrderStatusChangedAsync(
            notification,
            CancellationToken.None);

        await orderNotificationService.NotifyCashierOrderReadyAsync(
            order.CreatedBy,
            notification,
            CancellationToken.None);

        await orderNotificationService.NotifyHallOrderStatusChangedAsync(
            new HallOrderStatusChangedNotification(
                order.DailyOrderNumber,
                order.Status),
            CancellationToken.None);

        return new UpdateOrderStatusResponse(
            order.Id,
            order.DailyOrderNumber,
            order.Status,
            now);
    }
}
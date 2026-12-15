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

        var notification = new OrderStatusChangedNotification(
            order.Id,
            order.DailyOrderNumber,
            order.Status,
            now);

        await orderNotificationService.NotifyKitchenOrderStatusChangedAsync(
            notification,
            cancellationToken);

        await orderNotificationService.NotifyCashierOrderReadyAsync(
            order.CreatedBy,
            notification,
            cancellationToken);

        await orderNotificationService.NotifyHallOrderStatusChangedAsync(
            new HallOrderStatusChangedNotification(
                order.DailyOrderNumber,
                order.Status),
            cancellationToken);

        return new UpdateOrderStatusResponse(
            order.Id,
            order.DailyOrderNumber,
            order.Status,
            now);
    }
}
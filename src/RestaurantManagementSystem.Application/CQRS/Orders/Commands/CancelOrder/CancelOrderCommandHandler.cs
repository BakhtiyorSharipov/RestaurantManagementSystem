using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Interfaces.Notifications;
using RestaurantManagementSystem.Application.Responses.Notifications;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.CancelOrder;

public class CancelOrderCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider,
    IOrderNotificationService orderNotificationService)
    : IRequestHandler<CancelOrderCommand, CancelOrderResponse>
{
    public async Task<CancelOrderResponse> Handle(
        CancelOrderCommand command,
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
        
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role == nameof(EmployeeRole.Cashier) &&
            order.CreatedBy != currentUser.Id)
        {
            throw new UnauthorizedAccessException(
                "You cannot modify another cashier's order.");
        }

        if (order.Status == OrderStatus.Completed ||
            order.Status == OrderStatus.Cancelled)
        {
            throw new InvalidOperationException(
                "Completed or already cancelled orders cannot be cancelled.");
        }
        
        var hasKitchenItems = await context.OrderItems
            .AnyAsync(
                x => x.OrderId == order.Id && x.SendToKitchen,
                cancellationToken);

        var shouldNotifyKitchen =
            hasKitchenItems &&
            order.Status != OrderStatus.PendingPayment;

        var now = DateTimeOffset.UtcNow;

        order.Status = OrderStatus.Cancelled;
        order.CancelledAtUtc = now;
        order.CancelledBy = currentUser.Id;
        order.CancellationReason = command.Request.CancellationReason;

        await context.SaveChangesAsync(cancellationToken);

        var notification = new OrderStatusChangedNotification(
            order.Id,
            order.DailyOrderNumber,
            order.Status,
            now);

        if (shouldNotifyKitchen)
        {
            await orderNotificationService.NotifyKitchenOrderStatusChangedAsync(
                notification,
                cancellationToken);
        }

        await orderNotificationService.NotifyHallOrderStatusChangedAsync(
            new HallOrderStatusChangedNotification(
                order.DailyOrderNumber,
                order.Status),
            cancellationToken);
        
        return new CancelOrderResponse(
            order.Id,
            order.DailyOrderNumber,
            order.Status,
            order.CancellationReason,
            now);
    }
}
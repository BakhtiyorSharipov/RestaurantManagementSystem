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
            throw new ForbiddenException(
                "You cannot modify another cashier's order.");
        }

        if (order.Status == OrderStatus.Completed ||
            order.Status == OrderStatus.Cancelled)
        {
            throw new InvalidOperationException(
                "Completed or already cancelled orders cannot be cancelled.");
        }

        if (command.Request.OnlyIfUnpaid && order.Status != OrderStatus.PendingPayment)
        {
            throw new InvalidOperationException(
                "The order was paid in the meantime and was not cancelled.");
        }

        var reason = command.Request.CancellationReason?.Trim();

        // Money has been taken once an order is past PendingPayment, so the reason is part of the cash record.
        if (order.Status != OrderStatus.PendingPayment && string.IsNullOrEmpty(reason))
        {
            throw new FluentValidation.ValidationException(new[]
            {
                new FluentValidation.Results.ValidationFailure(
                    "CancellationReason",
                    "A reason is required to cancel a paid order.")
            });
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
        order.CancellationReason = string.IsNullOrEmpty(reason) ? null : reason;

        await context.SaveChangesAsync(cancellationToken);

        // The change is committed. Finish the follow-up reads and live notifications even if the
        // tablet that sent this request has dropped off the Wi-Fi in the meantime.

        var notification = new OrderStatusChangedNotification(
            order.Id,
            order.DailyOrderNumber,
            order.Status,
            now);

        if (shouldNotifyKitchen)
        {
            await orderNotificationService.NotifyKitchenOrderStatusChangedAsync(
                notification,
                CancellationToken.None);
        }

        await orderNotificationService.NotifyHallOrderStatusChangedAsync(
            new HallOrderStatusChangedNotification(
                order.DailyOrderNumber,
                order.Status),
            CancellationToken.None);
        
        return new CancelOrderResponse(
            order.Id,
            order.DailyOrderNumber,
            order.Status,
            order.CancellationReason,
            now);
    }
}
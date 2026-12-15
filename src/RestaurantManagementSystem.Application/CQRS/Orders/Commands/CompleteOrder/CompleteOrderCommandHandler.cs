
using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Interfaces.Notifications;
using RestaurantManagementSystem.Application.Responses.Notifications;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.CompleteOrder;

public class CompleteOrderCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider,
    IOrderNotificationService orderNotificationService)
    : IRequestHandler<CompleteOrderCommand, UpdateOrderStatusResponse>
{
    public async Task<UpdateOrderStatusResponse> Handle(
        CompleteOrderCommand command,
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

        if (order.Status != OrderStatus.Ready)
        {
            throw new InvalidOperationException(
                "Only ready orders can be completed.");
        }

        var now = DateTimeOffset.UtcNow;

        order.Status = OrderStatus.Completed;
        order.CompletedAtUtc = now;

        await context.SaveChangesAsync(cancellationToken);

        var notification = new OrderStatusChangedNotification(
            order.Id,
            order.DailyOrderNumber,
            order.Status,
            now);

        await orderNotificationService.NotifyKitchenOrderStatusChangedAsync(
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

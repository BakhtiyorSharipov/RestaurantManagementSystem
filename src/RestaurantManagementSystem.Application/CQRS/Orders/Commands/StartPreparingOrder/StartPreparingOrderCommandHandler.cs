using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Interfaces.Notifications;
using RestaurantManagementSystem.Application.Responses.Notifications;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.StartPreparingOrder;

public class StartPreparingOrderCommandHandler : IRequestHandler<StartPreparingOrderCommand, UpdateOrderStatusResponse>
{
    private readonly IRestaurantDbContext _context;
    private readonly IOrderNotificationService _orderNotificationService;

    public StartPreparingOrderCommandHandler(IRestaurantDbContext context,
        IOrderNotificationService orderNotificationService)
    {
        _context = context;
        _orderNotificationService = orderNotificationService;
    }

    public async Task<UpdateOrderStatusResponse> Handle(
        StartPreparingOrderCommand command,
        CancellationToken cancellationToken)
    {
        var order = await _context.Orders
            .FirstOrDefaultAsync(
                x => x.Id == command.OrderId,
                cancellationToken);

        if (order is null)
        {
            throw new KeyNotFoundException("Order not found.");
        }

        if (order.Status != OrderStatus.Paid)
        {
            throw new InvalidOperationException(
                "Only paid orders can be moved to preparing.");
        }

        var hasKitchenItems = await _context.OrderItems
            .AnyAsync(
                x => x.OrderId == order.Id && x.SendToKitchen,
                cancellationToken);

        if (!hasKitchenItems)
        {
            throw new InvalidOperationException(
                "This order has no kitchen items.");
        }

        var now = DateTimeOffset.UtcNow;

        order.Status = OrderStatus.Preparing;

        await _context.SaveChangesAsync(cancellationToken);

        // The change is committed. Send the live notifications even if the tablet that sent this
        // request has dropped off the Wi-Fi in the meantime.

        var notification = new OrderStatusChangedNotification(
            order.Id,
            order.DailyOrderNumber,
            order.Status,
            now);

        await _orderNotificationService.NotifyKitchenOrderStatusChangedAsync(
            notification,
            CancellationToken.None);

        await _orderNotificationService.NotifyHallOrderStatusChangedAsync(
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
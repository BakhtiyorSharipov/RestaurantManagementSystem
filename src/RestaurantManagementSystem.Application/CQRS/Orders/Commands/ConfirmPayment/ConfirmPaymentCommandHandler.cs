using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Interfaces.Notifications;
using RestaurantManagementSystem.Application.Responses.Notifications;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.ConfirmPayment;

public class ConfirmPaymentCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider,
    IOrderNotificationService orderNotificationService)
    : IRequestHandler<ConfirmPaymentCommand, ConfirmPaymentResponse>
{
    public async Task<ConfirmPaymentResponse> Handle(
        ConfirmPaymentCommand command,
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

        if (order.Status != OrderStatus.PendingPayment)
        {
            throw new InvalidOperationException(
                "Only orders awaiting payment can be paid.");
        }

        var payment = await context.Payments
            .FirstOrDefaultAsync(
                x => x.OrderId == order.Id,
                cancellationToken);

        if (payment is null)
        {
            throw new InvalidOperationException(
                "Payment record not found for this order.");
        }

        if (payment.Status != PaymentStatus.Pending)
        {
            throw new InvalidOperationException(
                "Payment has already been processed.");
        }

        if (payment.Method is null)
        {
            throw new InvalidOperationException(
                "Select a payment method before confirming payment.");
        }

        // Checked again: the limit, the setting or the customer may have changed since the
        // cashier chose "pay later".
        if (payment.Method == PaymentMethod.Account)
        {
            await Services.Customers.CustomerAccounts.EnsurePayLaterAllowedAsync(
                context, order, payment.Amount, cancellationToken);
        }

        var received = command.Request.AmountReceived;

        if (payment.Method == PaymentMethod.Cash && received.HasValue)
        {
            if (received.Value < payment.Amount)
            {
                throw new FluentValidation.ValidationException(new[]
                {
                    new FluentValidation.Results.ValidationFailure(
                        "AmountReceived",
                        "The amount received is less than the order total.")
                });
            }

            payment.AmountReceived = received.Value;
            payment.ChangeGiven = received.Value - payment.Amount;
        }

        var now = DateTimeOffset.UtcNow;

        payment.Status = PaymentStatus.Succeeded;
        payment.ConfirmedBy = currentUser.Id;
        payment.ConfirmedAtUtc = now;
        payment.TransactionReference = command.Request.TransactionReference;

        var hasKitchenItems = await context.OrderItems
            .AnyAsync(
                x => x.OrderId == order.Id && x.SendToKitchen,
                cancellationToken);

        order.Status = hasKitchenItems
            ? OrderStatus.Paid
            : OrderStatus.Ready;

        order.PaidAtUtc = now;

        await context.SaveChangesAsync(cancellationToken);

        // The change is committed. Finish the follow-up reads and live notifications even if the
        // tablet that sent this request has dropped off the Wi-Fi in the meantime.

        var notification = new OrderStatusChangedNotification(
            order.Id,
            order.DailyOrderNumber,
            order.Status,
            now);

        if (hasKitchenItems)
        {
            var kitchenItems = await context.OrderItems
                .AsNoTracking()
                .Include(x => x.Options)
                .Where(x => x.OrderId == order.Id && x.SendToKitchen)
                .Select(x => new KitchenOrderPaidItemNotification(
                    x.ProductName,
                    x.Quantity,
                    x.Options.Select(option =>
                        new KitchenOrderPaidOptionNotification(
                            option.OptionName,
                            option.Type
                        )).ToList(),
                    x.Note,
                    x.Unit,
                    x.Components
                            .Where(c => c.SendToKitchen)
                            .OrderBy(c => c.SortOrder)
                            .Select(c => new KitchenComponentResponse(
                                c.ProductName, c.GroupName, c.Quantity * x.Quantity, c.Unit))
                            .ToList()
                ))
                .ToListAsync(CancellationToken.None);

            await orderNotificationService.NotifyKitchenOrderPaidAsync(
                new KitchenOrderPaidNotification(
                    order.Id,
                    order.DailyOrderNumber,
                    order.OrderType,
                    kitchenItems,
                    now,
                    order.TableNumber),
                CancellationToken.None);
        }
        else
        {
            await orderNotificationService.NotifyCashierOrderReadyAsync(
                order.CreatedBy,
                notification,
                CancellationToken.None);
        }

        await orderNotificationService.NotifyHallOrderStatusChangedAsync(
            new HallOrderStatusChangedNotification(
                order.DailyOrderNumber,
                order.Status),
            CancellationToken.None);

        return new ConfirmPaymentResponse(
            order.Id,
            payment.Id,
            order.Status,
            payment.Status,
            payment.Method.Value,
            payment.Amount,
            now,
            payment.Provider,
            payment.AmountReceived,
            payment.ChangeGiven);
    }
}
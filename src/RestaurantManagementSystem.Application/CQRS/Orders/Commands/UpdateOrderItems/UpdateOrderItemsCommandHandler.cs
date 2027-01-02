using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Application.Services.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.UpdateOrderItems;

/// <summary>
/// Replaces the lines of an order that is still awaiting payment, so the cashier can correct it
/// (the customer adds a drink) without cancelling it and losing its order number.
/// </summary>
public class UpdateOrderItemsCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<UpdateOrderItemsCommand, CreateOrderResponse>
{
    public async Task<CreateOrderResponse> Handle(
        UpdateOrderItemsCommand command,
        CancellationToken cancellationToken)
    {
        var order = await context.Orders
            .FirstOrDefaultAsync(x => x.Id == command.OrderId, cancellationToken)
            ?? throw new KeyNotFoundException("Order not found.");

        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role == nameof(EmployeeRole.Cashier) && order.CreatedBy != currentUser.Id)
        {
            throw new ForbiddenException("You cannot modify another cashier's order.");
        }

        var payment = await context.Payments
            .FirstOrDefaultAsync(x => x.OrderId == order.Id, cancellationToken)
            ?? throw new InvalidOperationException("Payment record not found for this order.");

        if (order.Status != OrderStatus.PendingPayment || payment.Status != PaymentStatus.Pending)
        {
            throw new InvalidOperationException("Only orders awaiting payment can be changed.");
        }

        var customer = await OrderCustomers.FindAsync(context, command.Request.CustomerId, cancellationToken);

        if (customer?.Id != order.CustomerId)
        {
            // Another customer: their name and phone replace the previous customer's.
            order.CustomerId = customer?.Id;
            order.CustomerName = customer?.Name ?? order.CustomerName;
            order.CustomerPhone = customer?.Phone ?? order.CustomerPhone;
            order.DeliveryAddress = customer?.Address ?? order.DeliveryAddress;

            // Pay later belonged to the previous customer; choose the payment again.
            if (payment.Method == PaymentMethod.Account)
            {
                payment.Method = null;
            }
        }

        var newItems = await OrderPricing.BuildItemsAsync(
            context, command.Request.Items, order.Id, order.CustomerId, cancellationToken);

        var oldItems = await context.OrderItems
            .Include(x => x.Options)
            .Include(x => x.Components)
            .Where(x => x.OrderId == order.Id)
            .ToListAsync(cancellationToken);

        context.OrderItems.RemoveRange(oldItems);
        await context.OrderItems.AddRangeAsync(newItems, cancellationToken);

        order.TotalAmount = newItems.Sum(x => x.LineTotal);
        payment.Amount = order.TotalAmount;

        // Row versions on the order and payment turn a race with "confirm payment" into a 409.
        await context.SaveChangesAsync(cancellationToken);

        return OrderResponses.ToCreateResponse(order, newItems, payment);
    }
}

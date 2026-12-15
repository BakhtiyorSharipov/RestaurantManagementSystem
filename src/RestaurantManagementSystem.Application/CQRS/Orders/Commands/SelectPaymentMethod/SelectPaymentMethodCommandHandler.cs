using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.SelectPaymentMethod;

public class SelectPaymentMethodCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<SelectPaymentMethodCommand, SelectPaymentMethodResponse>
{
    public async Task<SelectPaymentMethodResponse> Handle(
        SelectPaymentMethodCommand command,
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

        if (order.Status != OrderStatus.PendingPayment)
        {
            throw new InvalidOperationException(
                "Payment method can only be selected for orders awaiting payment.");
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
                "Payment method can only be selected for pending payments.");
        }

        payment.Method = command.Request.Method;

        await context.SaveChangesAsync(cancellationToken);

        return new SelectPaymentMethodResponse(
            order.Id,
            payment.Id,
            payment.Method.Value,
            payment.Status,
            payment.Amount);
    }
}
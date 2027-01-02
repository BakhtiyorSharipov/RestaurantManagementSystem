using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Application.Services.Orders;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;

public class CreateOrderCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<CreateOrderCommand, CreateOrderResponse>
{
    public async Task<CreateOrderResponse> Handle(
        CreateOrderCommand command,
        CancellationToken cancellationToken)
    {
        var request = command.Request;
        var currentUserId = userDataProvider.GetCurrentUser().Id;

        if (request.ClientRequestId is { } requestId &&
            await FindRepeatAsync(requestId, currentUserId, cancellationToken) is { } repeat)
        {
            return repeat;
        }

        var now = DateTimeOffset.UtcNow;

        var businessTimeZone = BusinessClock.TimeZone;

        var businessDate = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(now, businessTimeZone).DateTime);

        var dailyOrderNumber = await context.GenerateDailyOrderNumberAsync(
            businessDate,
            cancellationToken);

        var customer = await OrderCustomers.FindAsync(context, request.CustomerId, cancellationToken);
        await OrderCustomers.EnsureRegularOrderAsync(context, request.RegularOrderId, customer, cancellationToken);

        if (request.OrderType == OrderType.Delivery &&
            string.IsNullOrWhiteSpace(OrderCustomers.OrFrom(request.DeliveryAddress, customer?.Address)))
        {
            throw new FluentValidation.ValidationException([
                new FluentValidation.Results.ValidationFailure(
                    "DeliveryAddress", "Enter a delivery address; this customer has none saved.")
            ]);
        }

        var orderId = Guid.NewGuid();
        var orderItems = await OrderPricing.BuildItemsAsync(
            context, request.Items, orderId, customer?.Id, cancellationToken);

        var totalAmount = orderItems.Sum(x => x.LineTotal);

        var order = new OrderEntity
        {
            Id = orderId,
            BusinessDate = businessDate,
            DailyOrderNumber = dailyOrderNumber,
            OrderType = request.OrderType,
            Status = OrderStatus.PendingPayment,
            TotalAmount = totalAmount,
            CustomerName = OrderCustomers.OrFrom(request.CustomerName, customer?.Name),
            CustomerPhone = OrderCustomers.OrFrom(request.CustomerPhone, customer?.Phone),
            DeliveryAddress = OrderCustomers.OrFrom(request.DeliveryAddress, customer?.Address),
            CustomerId = customer?.Id,
            RegularOrderId = request.RegularOrderId,
            DeliveryInstructions = request.DeliveryInstructions,
            TableNumber = request.OrderType == OrderType.DineIn
                ? string.IsNullOrWhiteSpace(request.TableNumber) ? null : request.TableNumber.Trim()
                : null,
            CreatedBy = currentUserId,
            ClientRequestId = request.ClientRequestId,
            CreatedAtUtc = now
        };

        var payment = new PaymentEntity
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            Method = null,
            Status = PaymentStatus.Pending,
            Amount = totalAmount,
            CreatedAtUtc = now
        };

        await context.Orders.AddAsync(order, cancellationToken);

        await context.OrderItems.AddRangeAsync(
            orderItems,
            cancellationToken);

        await context.Payments.AddAsync(payment, cancellationToken);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (request.ClientRequestId.HasValue)
        {
            // The same attempt arrived twice at the same moment and the other copy won.
            // The lookup reads without tracking, so this request's unsaved rows do not interfere.
            var winner = await FindRepeatAsync(
                request.ClientRequestId.Value, currentUserId, CancellationToken.None);

            if (winner is not null)
            {
                return winner;
            }

            throw;
        }

        return OrderResponses.ToCreateResponse(order, orderItems, payment);
    }

    private async Task<CreateOrderResponse?> FindRepeatAsync(
        Guid clientRequestId,
        Guid createdBy,
        CancellationToken cancellationToken)
    {
        var order = await context.Orders
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.ClientRequestId == clientRequestId && x.CreatedBy == createdBy,
                cancellationToken);

        if (order is null)
        {
            return null;
        }

        var items = await context.OrderItems
            .AsNoTracking()
            .Include(x => x.Options)
            .Include(x => x.Components)
            .Where(x => x.OrderId == order.Id)
            .ToListAsync(cancellationToken);

        var payment = await context.Payments
            .AsNoTracking()
            .SingleAsync(x => x.OrderId == order.Id, cancellationToken);

        return OrderResponses.ToCreateResponse(order, items, payment);
    }
}

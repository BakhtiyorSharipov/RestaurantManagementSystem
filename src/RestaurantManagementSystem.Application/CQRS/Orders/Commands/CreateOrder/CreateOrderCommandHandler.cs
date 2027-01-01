using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Application.Services;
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

        var productIds = request.Items
            .Select(x => x.ProductId)
            .Distinct()
            .ToList();

        var products = await context.Products
            .AsNoTracking()
            .Include(x => x.Options)
            .Where(x => productIds.Contains(x.Id) && x.IsActive && x.CategoryEntity.IsActive)
            .ToListAsync(cancellationToken);

        if (products.Count != productIds.Count)
        {
            throw new InvalidOperationException(
                "One or more products do not exist or are not on the menu.");
        }

        var productsById = products.ToDictionary(x => x.Id);

        var now = DateTimeOffset.UtcNow;

        var businessTimeZone = BusinessClock.TimeZone;

        var businessDate = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(now, businessTimeZone).DateTime);

        var dailyOrderNumber = await context.GenerateDailyOrderNumberAsync(
            businessDate,
            cancellationToken);

        var orderItems = new List<OrderItemEntity>();

        foreach (var itemRequest in request.Items)
        {
            var product = productsById[itemRequest.ProductId];

            var selectedOptionIds = itemRequest.Options?
                .Select(x => x.ProductOptionId)
                .ToHashSet() ?? [];

            var selectedOptions = product.Options
                .Where(x =>
                    x.IsActive &&
                    selectedOptionIds.Contains(x.Id))
                .ToList();

            if (selectedOptions.Count != selectedOptionIds.Count)
            {
                throw new InvalidOperationException(
                    $"One or more selected options are invalid for product '{product.Name}'.");
            }

            var orderItemId = Guid.NewGuid();

            var additionalPrice = selectedOptions
                .Sum(x => x.AdditionalPrice);

            var unitPrice = product.Price + additionalPrice;

            var orderItem = new OrderItemEntity
            {
                Id = orderItemId,
                ProductId = product.Id,
                ProductName = product.Name,
                UnitPrice = unitPrice,
                UnitCost = product.UnitCost,
                Quantity = itemRequest.Quantity,
                LineTotal = unitPrice * itemRequest.Quantity,
                SendToKitchen = product.SendToKitchen,

                Options = selectedOptions
                    .Select(option => new OrderItemOptionEntity
                    {
                        Id = Guid.NewGuid(),
                        OrderItemId = orderItemId,
                        OptionName = option.Name,
                        Type = option.Type,
                        AdditionalPrice = option.AdditionalPrice
                    })
                    .ToList()
            };

            orderItems.Add(orderItem);
        }

        var totalAmount = orderItems.Sum(x => x.LineTotal);

        var order = new OrderEntity
        {
            Id = Guid.NewGuid(),
            BusinessDate = businessDate,
            DailyOrderNumber = dailyOrderNumber,
            OrderType = request.OrderType,
            Status = OrderStatus.PendingPayment,
            TotalAmount = totalAmount,
            CustomerName = request.CustomerName,
            CustomerPhone = request.CustomerPhone,
            DeliveryAddress = request.DeliveryAddress,
            DeliveryInstructions = request.DeliveryInstructions,
            CreatedBy = currentUserId,
            ClientRequestId = request.ClientRequestId,
            CreatedAtUtc = now
        };

        foreach (var item in orderItems)
        {
            item.OrderId = order.Id;
        }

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

        return new CreateOrderResponse(
            order.Id,
            order.DailyOrderNumber,
            order.OrderType,
            order.Status,
            order.TotalAmount,
            orderItems.Select(x => new CreateOrderItemResponse(
                x.ProductId,
                x.ProductName,
                x.UnitPrice,
                x.Quantity,
                x.LineTotal,
                x.SendToKitchen,
                x.Options.Select(option => new CreateOrderItemOptionResponse(
                    option.OptionName,
                    option.Type,
                    option.AdditionalPrice
                )).ToList()
            )).ToList(),
            new CreateOrderPaymentResponse(
                payment.Method,
                payment.Status,
                payment.Amount
            ),
            order.CreatedAtUtc
        );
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
            .Where(x => x.OrderId == order.Id)
            .ToListAsync(cancellationToken);

        var payment = await context.Payments
            .AsNoTracking()
            .SingleAsync(x => x.OrderId == order.Id, cancellationToken);

        return new CreateOrderResponse(
            order.Id,
            order.DailyOrderNumber,
            order.OrderType,
            order.Status,
            order.TotalAmount,
            items.Select(x => new CreateOrderItemResponse(
                x.ProductId,
                x.ProductName,
                x.UnitPrice,
                x.Quantity,
                x.LineTotal,
                x.SendToKitchen,
                x.Options.Select(option => new CreateOrderItemOptionResponse(
                    option.OptionName,
                    option.Type,
                    option.AdditionalPrice
                )).ToList()
            )).ToList(),
            new CreateOrderPaymentResponse(
                payment.Method,
                payment.Status,
                payment.Amount
            ),
            order.CreatedAtUtc);
    }
}

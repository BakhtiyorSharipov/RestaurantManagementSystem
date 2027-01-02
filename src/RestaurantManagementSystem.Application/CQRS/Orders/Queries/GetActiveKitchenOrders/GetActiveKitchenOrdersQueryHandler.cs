using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetActiveKitchenOrders;

public class GetActiveKitchenOrdersQueryHandler(
    IRestaurantDbContext context)
    : IRequestHandler<GetActiveKitchenOrdersQuery, List<KitchenOrderResponse>>
{
    public async Task<List<KitchenOrderResponse>> Handle(
        GetActiveKitchenOrdersQuery query,
        CancellationToken cancellationToken)
    {
        var oldestBusinessDate = BusinessClock.Today().AddDays(-1);

        var orders = await context.Orders
            .AsNoTracking()
            .Where(x => x.BusinessDate >= oldestBusinessDate)
            .Where(x =>
                x.Status == OrderStatus.Paid ||
                x.Status == OrderStatus.Preparing ||
                x.Status == OrderStatus.Ready)
            .Where(order => context.OrderItems.Any(item =>
                item.OrderId == order.Id && item.SendToKitchen))
            .ToListAsync(cancellationToken);

        if (orders.Count == 0)
            return [];

        var orderIds = orders
            .Select(x => x.Id)
            .ToList();

        var orderItems = await context.OrderItems
            .AsNoTracking()
            .Include(x => x.Options)
            .Include(x => x.Components)
            .Where(x =>
                orderIds.Contains(x.OrderId) &&
                x.SendToKitchen)
            .ToListAsync(cancellationToken);

        var itemsByOrderId = orderItems
            .GroupBy(x => x.OrderId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(item =>
                    new KitchenOrderItemResponse(
                        item.ProductName,
                        item.Quantity,
                        item.Options.Select(option =>
                            new KitchenOrderItemOptionResponse(
                                option.OptionName,
                                option.Type
                            )).ToList(),
                        item.Note,
                        item.Unit,
                        item.Components
                                .Where(c => c.SendToKitchen)
                                .OrderBy(c => c.SortOrder)
                                .Select(c => new KitchenComponentResponse(
                                    c.ProductName, c.GroupName, c.Quantity * item.Quantity, c.Unit))
                                .ToList()
                    )).ToList()
            );

        return orders
            .Select(order => new KitchenOrderResponse(
                order.Id,
                order.DailyOrderNumber,
                order.OrderType,
                order.Status,
                itemsByOrderId[order.Id],
                order.CreatedAtUtc,
                order.PaidAtUtc,
                order.TableNumber
            ))
            .OrderBy(x => x.CreatedAtUtc)
            .ToList();
    }
}
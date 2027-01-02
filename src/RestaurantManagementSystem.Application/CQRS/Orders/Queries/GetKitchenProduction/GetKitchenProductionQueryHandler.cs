using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetKitchenProduction;

/// <summary>
/// Totals per kitchen product for today's business day, over every paid order (cancelled and
/// unpaid ones are left out). The morning crew sees at once how much to prepare.
/// </summary>
public class GetKitchenProductionQueryHandler(IRestaurantDbContext context)
    : IRequestHandler<GetKitchenProductionQuery, List<KitchenProductionResponse>>
{
    public async Task<List<KitchenProductionResponse>> Handle(
        GetKitchenProductionQuery query,
        CancellationToken cancellationToken)
    {
        var today = BusinessClock.Today();

        var orders = context.Orders
            .AsNoTracking()
            .Where(order =>
                order.BusinessDate == today &&
                (order.Status == OrderStatus.Paid ||
                 order.Status == OrderStatus.Preparing ||
                 order.Status == OrderStatus.Ready ||
                 order.Status == OrderStatus.Completed))
            .Select(order => new
            {
                order.Id,
                IsDone = order.Status == OrderStatus.Ready || order.Status == OrderStatus.Completed
            });

        var plain = await orders
            .Join(
                context.OrderItems.AsNoTracking().Where(item => item.SendToKitchen && !item.IsCombo),
                order => order.Id,
                item => item.OrderId,
                (order, item) => new ProductionRow(
                    item.ProductId, item.ProductName, item.Unit, item.Quantity, order.Id, order.IsDone))
            .ToListAsync(cancellationToken);

        var inCombos = await orders
            .Join(
                context.OrderItems.AsNoTracking().Where(item => item.IsCombo),
                order => order.Id,
                item => item.OrderId,
                (order, item) => new { order, item })
            .Join(
                context.OrderItemComponents.AsNoTracking().Where(component => component.SendToKitchen),
                x => x.item.Id,
                component => component.OrderItemId,
                (x, component) => new ProductionRow(
                    component.ProductId,
                    component.ProductName,
                    component.Unit,
                    component.Quantity * x.item.Quantity,
                    x.order.Id,
                    x.order.IsDone))
            .ToListAsync(cancellationToken);

        var rows = plain
            .Concat(inCombos)
            .GroupBy(x => (x.ProductId, x.ProductName, x.Unit))
            .Select(group => new KitchenProductionResponse(
                group.Key.ProductId,
                group.Key.ProductName,
                group.Key.Unit,
                group.Sum(x => x.Quantity),
                group.Sum(x => x.IsDone ? x.Quantity : 0),
                group.Select(x => x.OrderId).Distinct().Count()))
            .ToList();

        return rows
            .OrderByDescending(x => x.OrdersCount)
            .ThenBy(x => x.ProductName)
            .ToList();
    }

    private sealed record ProductionRow(
        Guid ProductId,
        string ProductName,
        SalesUnit Unit,
        decimal Quantity,
        Guid OrderId,
        bool IsDone);
}

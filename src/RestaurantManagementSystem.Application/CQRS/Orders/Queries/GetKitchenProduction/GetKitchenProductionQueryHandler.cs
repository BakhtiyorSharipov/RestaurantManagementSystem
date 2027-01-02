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

        var rows = await context.Orders
            .AsNoTracking()
            .Where(order =>
                order.BusinessDate == today &&
                (order.Status == OrderStatus.Paid ||
                 order.Status == OrderStatus.Preparing ||
                 order.Status == OrderStatus.Ready ||
                 order.Status == OrderStatus.Completed))
            .Join(
                context.OrderItems.AsNoTracking().Where(item => item.SendToKitchen),
                order => order.Id,
                item => item.OrderId,
                (order, item) => new
                {
                    item.ProductId,
                    item.ProductName,
                    item.Unit,
                    item.Quantity,
                    order.Id,
                    IsDone = order.Status == OrderStatus.Ready || order.Status == OrderStatus.Completed
                })
            .GroupBy(x => new { x.ProductId, x.ProductName, x.Unit })
            .Select(group => new KitchenProductionResponse(
                group.Key.ProductId,
                group.Key.ProductName,
                group.Key.Unit,
                group.Sum(x => x.Quantity),
                group.Sum(x => x.IsDone ? x.Quantity : 0),
                group.Select(x => x.Id).Distinct().Count()))
            .ToListAsync(cancellationToken);

        return rows
            .OrderByDescending(x => x.OrdersCount)
            .ThenBy(x => x.ProductName)
            .ToList();
    }
}

using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetHallActiveOrders;

public class GetHallActiveOrdersQueryHandler(
    IRestaurantDbContext context)
    : IRequestHandler<GetHallActiveOrdersQuery, List<HallActiveOrderResponse>>
{
    public async Task<List<HallActiveOrderResponse>> Handle(
        GetHallActiveOrdersQuery query,
        CancellationToken cancellationToken)
    {
        var businessTimeZone = BusinessClock.TimeZone;

        var businessDate = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(
                DateTimeOffset.UtcNow,
                businessTimeZone).DateTime);

        return await context.Orders
            .AsNoTracking()
            .Where(x =>
                x.BusinessDate >= businessDate.AddDays(-1) &&
                (x.Status == OrderStatus.Paid ||
                 x.Status == OrderStatus.Preparing ||
                 x.Status == OrderStatus.Ready))
            .OrderBy(x => x.BusinessDate)
            .ThenBy(x => x.DailyOrderNumber)
            .Select(x => new HallActiveOrderResponse(
                x.DailyOrderNumber,
                x.Status))
            .ToListAsync(cancellationToken);
    }
}
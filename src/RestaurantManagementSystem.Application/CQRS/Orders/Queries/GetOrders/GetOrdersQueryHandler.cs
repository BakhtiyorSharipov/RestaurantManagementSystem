using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetOrders;

public class GetOrdersQueryHandler
    : IRequestHandler<GetOrdersQuery, PaginationResponse<OrderListItemResponse>>
{
    private readonly IRestaurantDbContext _context;
    private readonly IUserDataProvider _userDataProvider;

    public GetOrdersQueryHandler(IRestaurantDbContext context, IUserDataProvider userDataProvider)
    {
        _context = context;
        _userDataProvider = userDataProvider;
    }

    public async Task<PaginationResponse<OrderListItemResponse>> Handle(
        GetOrdersQuery query,
        CancellationToken cancellationToken)
    {
        var currentUser = _userDataProvider.GetCurrentUser();

        var ordersQuery = _context.Orders
            .AsNoTracking()
            .AsQueryable();

        if (currentUser.Role == nameof(EmployeeRole.Cashier))
        {
            ordersQuery = ordersQuery.Where(x => x.CreatedBy == currentUser.Id);
        }

        if (query.Status.HasValue)
        {
            ordersQuery = ordersQuery.Where(x => x.Status == query.Status.Value);
        }

        if (query.OrderType.HasValue)
        {
            ordersQuery = ordersQuery.Where(x => x.OrderType == query.OrderType.Value);
        }

        if (query.StartDate.HasValue)
        {
            ordersQuery = ordersQuery.Where(x => x.BusinessDate >= query.StartDate.Value);
        }

        if (query.EndDate.HasValue)
        {
            ordersQuery = ordersQuery.Where(x => x.BusinessDate <= query.EndDate.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();

            ordersQuery = ordersQuery.Where(x =>
                x.DailyOrderNumber.ToString().Contains(search) ||
                (x.CustomerName != null &&
                 x.CustomerName.Contains(search)) ||
                (x.CustomerPhone != null &&
                 x.CustomerPhone.Contains(search)));
        }

        var totalCount = await ordersQuery.CountAsync(cancellationToken);

        var page = Math.Max(query.Pagination.Page, 1);
        var pageSize = Math.Clamp(query.Pagination.PageSize, 1, 100);

        var orders = await ordersQuery
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new OrderListItemResponse(
                x.Id,
                x.DailyOrderNumber,
                x.OrderType,
                x.Status,
                x.TotalAmount,
                x.CustomerName,
                x.CustomerPhone,
                x.CreatedAtUtc,
                x.PaidAtUtc))
            .ToListAsync(cancellationToken);

        return new PaginationResponse<OrderListItemResponse>(
            page,
            pageSize,
            totalCount,
            orders);
    }
}
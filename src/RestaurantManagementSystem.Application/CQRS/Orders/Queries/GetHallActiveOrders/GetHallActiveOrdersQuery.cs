using MediatR;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetHallActiveOrders;

public record GetHallActiveOrdersQuery
    : IRequest<List<HallActiveOrderResponse>>;
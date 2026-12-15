using MediatR;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetOrderById;

public record GetOrderByIdQuery(Guid OrderId)
    : IRequest<GetOrderByIdResponse>;
using MediatR;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.CancelOrder;

public record CancelOrderCommand(
    Guid OrderId,
    CancelOrderRequest Request)
    : IRequest<CancelOrderResponse>;
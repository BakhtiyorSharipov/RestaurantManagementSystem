using MediatR;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.CompleteOrder;

public record CompleteOrderCommand(Guid OrderId)
    : IRequest<UpdateOrderStatusResponse>;
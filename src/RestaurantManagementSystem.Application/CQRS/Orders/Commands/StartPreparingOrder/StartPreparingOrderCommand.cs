using MediatR;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.StartPreparingOrder;

public record StartPreparingOrderCommand(Guid OrderId)
    : IRequest<UpdateOrderStatusResponse>;
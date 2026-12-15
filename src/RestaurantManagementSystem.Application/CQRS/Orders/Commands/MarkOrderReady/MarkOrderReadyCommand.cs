using MediatR;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.MarkOrderReady;

public record MarkOrderReadyCommand(Guid OrderId)
    : IRequest<UpdateOrderStatusResponse>;
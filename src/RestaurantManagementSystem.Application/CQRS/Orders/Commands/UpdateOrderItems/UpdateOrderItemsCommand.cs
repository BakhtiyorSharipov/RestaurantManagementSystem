using MediatR;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.UpdateOrderItems;

public record UpdateOrderItemsCommand(
    Guid OrderId,
    UpdateOrderItemsRequest Request) : IRequest<CreateOrderResponse>;

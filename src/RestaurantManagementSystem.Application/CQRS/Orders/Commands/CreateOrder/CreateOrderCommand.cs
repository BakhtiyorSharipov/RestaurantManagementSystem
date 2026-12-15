using MediatR;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;

public record CreateOrderCommand(CreateOrderRequest Request) : IRequest<CreateOrderResponse>;
using MediatR;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.SelectPaymentMethod;

public record SelectPaymentMethodCommand(
    Guid OrderId,
    SelectPaymentMethodRequest Request)
    : IRequest<SelectPaymentMethodResponse>;
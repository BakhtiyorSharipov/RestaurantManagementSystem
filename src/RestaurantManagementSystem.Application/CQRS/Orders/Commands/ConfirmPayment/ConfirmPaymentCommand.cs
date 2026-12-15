using MediatR;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Requests.Products;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.ConfirmPayment;

public record ConfirmPaymentCommand(
    Guid OrderId,
    ConfirmPaymentRequest Request)
    : IRequest<ConfirmPaymentResponse>;
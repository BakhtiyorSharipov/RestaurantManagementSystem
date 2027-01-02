using MediatR;
using RestaurantManagementSystem.Application.Requests.Products;
using RestaurantManagementSystem.Application.Responses.Products;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.UpdateCombo;

public record UpdateComboCommand(
    Guid ProductId,
    UpdateComboRequest Request) : IRequest<ComboDto>;

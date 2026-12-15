using MediatR;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.DeactivateProduct;

public record DeactivateProductCommand(Guid Id) : IRequest;
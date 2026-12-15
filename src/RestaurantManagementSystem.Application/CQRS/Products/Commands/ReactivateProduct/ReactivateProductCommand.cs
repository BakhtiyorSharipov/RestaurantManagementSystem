using MediatR;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.ReactivateProduct;

public record ReactivateProductCommand(Guid Id) : IRequest;
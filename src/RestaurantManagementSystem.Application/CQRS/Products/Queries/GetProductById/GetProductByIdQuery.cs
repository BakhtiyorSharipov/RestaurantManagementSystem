using MediatR;
using RestaurantManagementSystem.Application.Responses.Products;

namespace RestaurantManagementSystem.Application.CQRS.Products.Queries.GetProductById;

public record GetProductByIdQuery(Guid Id) : IRequest<ProductDto>;
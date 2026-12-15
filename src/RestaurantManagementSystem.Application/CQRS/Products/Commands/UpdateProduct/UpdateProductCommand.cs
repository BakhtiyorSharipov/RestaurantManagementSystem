using MediatR;
using RestaurantManagementSystem.Application.Requests.Products;
using RestaurantManagementSystem.Application.Responses.Products;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.UpdateProduct;

public record UpdateProductCommand(
    Guid Id,
    UpdateProductRequest Request) : IRequest<ProductDto>;
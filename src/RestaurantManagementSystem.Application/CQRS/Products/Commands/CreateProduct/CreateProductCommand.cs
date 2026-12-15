using MediatR;
using RestaurantManagementSystem.Application.Requests.Products;
using RestaurantManagementSystem.Application.Responses.Products;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.CreateProduct;

public record CreateProductCommand(
    CreateProductRequest Request) : IRequest<ProductDto>;
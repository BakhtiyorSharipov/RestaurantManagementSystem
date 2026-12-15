using MediatR;
using RestaurantManagementSystem.Application.Requests.Products;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.Products;

namespace RestaurantManagementSystem.Application.CQRS.Products.Queries.GetProducts;

public record GetProductsQuery(GetProductsRequest Request)
    : IRequest<PaginationResponse<ProductListDto>>;
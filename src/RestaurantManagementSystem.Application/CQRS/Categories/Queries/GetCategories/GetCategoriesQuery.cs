using MediatR;
using RestaurantManagementSystem.Application.Requests.Categories;
using RestaurantManagementSystem.Application.Responses.Categories;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Queries.GetCategories;

public record GetCategoriesQuery(
    GetCategoriesRequest Request) : IRequest<PaginationResponse<CategoryDto>>;
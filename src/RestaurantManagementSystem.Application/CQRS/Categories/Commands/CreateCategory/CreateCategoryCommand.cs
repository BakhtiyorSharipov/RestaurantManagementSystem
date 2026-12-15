using MediatR;
using RestaurantManagementSystem.Application.Requests.Categories;
using RestaurantManagementSystem.Application.Responses.Categories;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Commands.CreateCategory;

public record CreateCategoryCommand(
    CreateCategoryRequest Request) : IRequest<CategoryDto>;
using MediatR;
using RestaurantManagementSystem.Application.Requests.Categories;
using RestaurantManagementSystem.Application.Responses.Categories;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Commands.UpdateCategory;

public record UpdateCategoryCommand(
    Guid Id,
    UpdateCategoryRequest Request) : IRequest<CategoryDto>;
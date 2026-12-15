using MediatR;
using RestaurantManagementSystem.Application.Responses.Categories;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Queries.GetCategoryById;

public record GetCategoryByIdQuery(Guid Id) : IRequest<CategoryDto>;
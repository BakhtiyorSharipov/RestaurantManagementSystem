using RestaurantManagementSystem.Application.Requests.Common;

namespace RestaurantManagementSystem.Application.Requests.Categories;

public record GetCategoriesRequest : PaginationRequest
{
    public string? Search { get; init; }
    public bool? IsActive { get; init; }
}
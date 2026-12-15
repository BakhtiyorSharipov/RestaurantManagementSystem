using RestaurantManagementSystem.Application.Requests.Common;

namespace RestaurantManagementSystem.Application.Requests.ExpenseCategories;

public record GetExpenseCategoriesRequest : PaginationRequest
{
    public string? Search { get; init; }
    public bool? IsActive { get; init; }
}
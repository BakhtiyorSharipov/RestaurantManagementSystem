using RestaurantManagementSystem.Application.Requests.Common;

namespace RestaurantManagementSystem.Application.Requests.Products;

public record GetProductsRequest : PaginationRequest
{
    public string? Search { get; init; }

    public Guid? CategoryId { get; init; }

    public bool? IsActive { get; init; }

    public bool? SendToKitchen { get; init; }
}
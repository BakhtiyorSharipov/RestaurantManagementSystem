using RestaurantManagementSystem.Domain.Enums;
namespace RestaurantManagementSystem.Application.Requests.Products;
using Microsoft.AspNetCore.Http;

public record UpdateProductRequest(
    Guid CategoryId,
    string Name,
    decimal Price,
    decimal UnitCost,
    bool SendToKitchen,
    IFormFile? Image,
    bool RemoveImage,
    List<ProductOptionRequest>? Options = null,
    bool ReplaceOptions = false,
    SalesUnit Unit = SalesUnit.Piece,
    string? QuickAmounts = null);
using RestaurantManagementSystem.Domain.Enums;
using Microsoft.AspNetCore.Http;

namespace RestaurantManagementSystem.Application.Requests.Products;

public record CreateProductRequest(
    Guid CategoryId,
    string Name,
    decimal Price,
    decimal UnitCost,
    bool SendToKitchen,
    IFormFile? Image,
    List<ProductOptionRequest>? Options = null,
    SalesUnit Unit = SalesUnit.Piece,
    // Comma-separated one-tap amounts for the till, for example "1, 5, 10, 25".
    string? QuickAmounts = null);
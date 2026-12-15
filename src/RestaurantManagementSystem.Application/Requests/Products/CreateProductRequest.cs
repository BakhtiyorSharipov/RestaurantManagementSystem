using Microsoft.AspNetCore.Http;

namespace RestaurantManagementSystem.Application.Requests.Products;

public record CreateProductRequest(
    Guid CategoryId,
    string Name,
    decimal Price,
    decimal UnitCost,
    bool SendToKitchen,
    IFormFile? Image,
    List<ProductOptionRequest>? Options = null);
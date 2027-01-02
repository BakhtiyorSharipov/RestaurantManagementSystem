namespace RestaurantManagementSystem.Application.Responses.Products;

public record ProductDto(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
    string Name,
    decimal Price,
    decimal UnitCost,
    bool SendToKitchen,
    bool IsActive,
    string? ImageUrl,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    List<ProductOptionDto> Options,
    RestaurantManagementSystem.Domain.Enums.SalesUnit Unit = RestaurantManagementSystem.Domain.Enums.SalesUnit.Piece,
    IReadOnlyList<decimal>? QuickAmounts = null,
    bool IsCombo = false,
    ComboDto? Combo = null);
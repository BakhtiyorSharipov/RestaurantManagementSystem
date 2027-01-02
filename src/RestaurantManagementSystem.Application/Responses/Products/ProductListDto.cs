namespace RestaurantManagementSystem.Application.Responses.Products;

public record ProductListDto(
    Guid Id,
    Guid CategoryId,
    string CategoryName,
    string Name,
    decimal Price,
    bool SendToKitchen,
    bool IsActive,
    string? ImageUrl,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    RestaurantManagementSystem.Domain.Enums.SalesUnit Unit = RestaurantManagementSystem.Domain.Enums.SalesUnit.Piece,
    IReadOnlyList<decimal>? QuickAmounts = null,
    bool IsCombo = false);
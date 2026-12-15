using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Products;

public record ProductOptionDto(
    Guid Id,
    string Name,
    ProductOptionType Type,
    decimal AdditionalPrice);
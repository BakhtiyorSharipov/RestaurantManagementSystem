using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Requests.Products;

public record ProductOptionRequest(
    string Name,
    ProductOptionType Type,
    decimal AdditionalPrice);
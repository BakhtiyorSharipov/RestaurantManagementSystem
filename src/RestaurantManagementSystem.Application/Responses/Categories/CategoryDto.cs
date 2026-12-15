namespace RestaurantManagementSystem.Application.Responses.Categories;

public record CategoryDto(
    Guid Id,
    string Name,
    bool IsActive,
    DateTimeOffset CreatedAtUtc);
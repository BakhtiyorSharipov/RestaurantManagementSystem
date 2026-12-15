namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record RevenueCategoryDto(
    Guid CategoryId,
    string CategoryName,
    decimal Revenue);
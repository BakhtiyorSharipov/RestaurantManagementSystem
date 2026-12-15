namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record TopSellingProductDto(
    Guid ProductId,
    string ProductName,
    int QuantitySold,
    decimal TotalRevenue);
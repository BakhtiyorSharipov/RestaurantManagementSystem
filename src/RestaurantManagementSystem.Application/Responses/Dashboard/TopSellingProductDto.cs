namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record TopSellingProductDto(
    Guid ProductId,
    string ProductName,
    decimal QuantitySold,
    decimal TotalRevenue,
    RestaurantManagementSystem.Domain.Enums.SalesUnit Unit = RestaurantManagementSystem.Domain.Enums.SalesUnit.Piece);
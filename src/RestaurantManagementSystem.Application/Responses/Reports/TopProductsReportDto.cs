public record TopProductsReportDto(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    List<ReportTopSellingProductDto> Products);

public record ReportTopSellingProductDto(
    Guid ProductId,
    string ProductName,
    decimal QuantitySold,
    decimal TotalRevenue,
    RestaurantManagementSystem.Domain.Enums.SalesUnit Unit = RestaurantManagementSystem.Domain.Enums.SalesUnit.Piece);
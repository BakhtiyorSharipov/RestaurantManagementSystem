using RestaurantManagementSystem.Domain.Enums;

public record TopProductsReportDto(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    List<ReportTopSellingProductDto> Products);

public record ReportTopSellingProductDto(
    Guid ProductId,
    string ProductName,
    decimal QuantitySold,
    decimal TotalRevenue,
    SalesUnit Unit = SalesUnit.Piece);
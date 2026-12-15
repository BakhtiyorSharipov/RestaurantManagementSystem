public record TopProductsReportDto(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    List<ReportTopSellingProductDto> Products);

public record ReportTopSellingProductDto(
    Guid ProductId,
    string ProductName,
    int QuantitySold,
    decimal TotalRevenue);
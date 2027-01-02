using RestaurantManagementSystem.Domain.Enums;

public record TopProductsReportDto(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    List<ReportTopSellingProductDto> Products,
    // Products sold inside combos (the combo itself is in Products with its revenue).
    List<ReportComboContentDto>? InCombos = null);

public record ReportComboContentDto(
    Guid ProductId,
    string ProductName,
    decimal QuantitySold,
    SalesUnit Unit);

public record ReportTopSellingProductDto(
    Guid ProductId,
    string ProductName,
    decimal QuantitySold,
    decimal TotalRevenue,
    SalesUnit Unit = SalesUnit.Piece);
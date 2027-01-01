namespace RestaurantManagementSystem.Application.Responses.Reports;

public record SalesReportDto(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    decimal TotalRevenue,
    int CompletedOrdersCount,
    int CancelledOrdersCount,
    decimal AverageOrderValue,
    // Revenue split by payment method and non-cash provider (Cash, Non-cash / Alif, ...).
    IReadOnlyList<SalesByPaymentDto>? ByPayment = null);

public record SalesByPaymentDto(
    Domain.Enums.PaymentMethod? Method,
    string? Provider,
    int OrdersCount,
    decimal Amount);
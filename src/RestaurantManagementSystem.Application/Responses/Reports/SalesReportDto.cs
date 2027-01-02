namespace RestaurantManagementSystem.Application.Responses.Reports;

public record SalesReportDto(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    decimal TotalRevenue,
    int CompletedOrdersCount,
    int CancelledOrdersCount,
    decimal AverageOrderValue,
    // Revenue split by payment method and non-cash provider (Cash, Non-cash / Alif, ...).
    IReadOnlyList<SalesByPaymentDto>? ByPayment = null,
    // Walk-in sales apart from sales to regular customers, and what customers paid on account.
    CustomerSalesDto? Customers = null);

public record CustomerSalesDto(
    int WalkInOrdersCount,
    decimal WalkInRevenue,
    int CustomerOrdersCount,
    decimal CustomerRevenue,
    // The part of customer revenue bought on account (pay later), not yet money in the till.
    decimal OnAccountRevenue,
    IReadOnlyList<CustomerSalesRowDto> ByCustomer,
    // Money customers paid towards their accounts in the period (cash in the till or non-cash).
    decimal PaymentsReceived,
    IReadOnlyList<SalesByPaymentDto> PaymentsReceivedByMethod);

public record CustomerSalesRowDto(
    Guid CustomerId,
    string CustomerName,
    int OrdersCount,
    decimal Revenue,
    decimal OnAccount);

public record SalesByPaymentDto(
    Domain.Enums.PaymentMethod? Method,
    string? Provider,
    int OrdersCount,
    decimal Amount);
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Customers;

// Balance: what the customer owes for orders bought on account, minus what they paid.
public record CustomerListDto(
    Guid Id,
    string Name,
    string? Phone,
    string? Address,
    bool AllowPayLater,
    decimal? CreditLimit,
    bool IsActive,
    decimal Balance,
    DateTimeOffset CreatedAtUtc);

public record CustomerDto(
    Guid Id,
    string Name,
    string? Phone,
    string? Address,
    string? Notes,
    bool AllowPayLater,
    decimal? CreditLimit,
    bool IsActive,
    decimal Balance,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    List<CustomerPriceDto> Prices,
    List<RegularOrderDto> RegularOrders);

public record CustomerPriceDto(
    Guid ProductId,
    string ProductName,
    SalesUnit Unit,
    decimal MenuPrice,
    decimal Price,
    bool IsActive);

public record RegularOrderDto(
    Guid Id,
    Guid CustomerId,
    string CustomerName,
    string Name,
    int DaysOfWeek,
    OrderType OrderType,
    string? Note,
    bool IsActive,
    List<RegularOrderItemDto> Items);

public record RegularOrderItemDto(
    Guid ProductId,
    string ProductName,
    SalesUnit Unit,
    decimal Quantity,
    bool IsAvailable);

// A regular order due today. DoneOrderNumber: today's order already made from it, if any.
public record TodayRegularOrderDto(
    RegularOrderDto Order,
    string? CustomerPhone,
    string? CustomerAddress,
    int? DoneOrderNumber);

public record CustomerPaymentDto(
    Guid Id,
    Guid CustomerId,
    decimal Amount,
    PaymentMethod Method,
    string? Provider,
    string? Note,
    DateTimeOffset ReceivedAtUtc,
    decimal Balance);

// Amount: positive for an order bought on account (owed), negative for a payment.
public record CustomerStatementEntryDto(
    DateTimeOffset AtUtc,
    string Kind,
    decimal Amount,
    Guid? OrderId,
    int? OrderNumber,
    Guid? PaymentId,
    PaymentMethod? Method,
    string? Provider,
    string? Note,
    bool IsCancelled);

public record CustomerStatementDto(
    Guid CustomerId,
    string CustomerName,
    DateOnly FromDate,
    DateOnly ToDate,
    decimal OpeningBalance,
    decimal ClosingBalance,
    decimal Balance,
    List<CustomerStatementEntryDto> Entries);

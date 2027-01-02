using RestaurantManagementSystem.Application.Requests.Common;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Requests.Customers;

// AllowPayLater and CreditLimit are set by managers only; a cashier's new customer never has them.
public record CreateCustomerRequest(
    string Name,
    string? Phone,
    string? Address,
    string? Notes,
    bool AllowPayLater = false,
    decimal? CreditLimit = null);

public record UpdateCustomerRequest(
    string Name,
    string? Phone,
    string? Address,
    string? Notes,
    bool AllowPayLater = false,
    decimal? CreditLimit = null);

public record GetCustomersRequest : PaginationRequest
{
    // Part of the name, or of the phone number (digits are matched in any format).
    public string? Search { get; init; }
    public bool? IsActive { get; init; }
}

public record UpdateCustomerPricesRequest(List<CustomerPriceRequest>? Prices);

public record CustomerPriceRequest(Guid ProductId, decimal Price);

public record RecordCustomerPaymentRequest(
    decimal Amount,
    PaymentMethod Method,
    string? Provider = null,
    string? Note = null);

public record CancelCustomerPaymentRequest(string Reason);

public record SaveRegularOrderRequest(
    string Name,
    int DaysOfWeek,
    OrderType OrderType,
    string? Note,
    List<RegularOrderItemRequest>? Items);

public record RegularOrderItemRequest(Guid ProductId, decimal Quantity);

// Both dates in business days (Asia/Dushanbe). Defaults: the last 30 days.
public record GetCustomerStatementRequest(DateOnly? FromDate = null, DateOnly? ToDate = null);

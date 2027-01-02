using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Orders;

/// <summary>A product inside a combo line. Quantity is per one combo.</summary>
public record OrderItemComponentResponse(
    Guid ProductId,
    string ProductName,
    string? GroupName,
    decimal Quantity,
    SalesUnit Unit,
    decimal ExtraPrice);

/// <summary>
/// A product the kitchen prepares for a combo line. Quantity is the total for the line
/// (2 combos with 1 burger each = 2 burgers).
/// </summary>
public record KitchenComponentResponse(
    string ProductName,
    string? GroupName,
    decimal Quantity,
    SalesUnit Unit);

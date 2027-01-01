using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Responses.Orders;

// Done: the part of Quantity in orders that are already ready or completed.
public record KitchenProductionResponse(
    Guid ProductId,
    string ProductName,
    SalesUnit Unit,
    decimal Quantity,
    decimal Done,
    int OrdersCount);

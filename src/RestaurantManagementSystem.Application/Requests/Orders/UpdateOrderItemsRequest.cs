namespace RestaurantManagementSystem.Application.Requests.Orders;

/// <summary>The complete new list of lines for an order that is not paid yet.</summary>
public record UpdateOrderItemsRequest(
    List<CreateOrderItemRequest> Items,
    Guid? CustomerId = null);

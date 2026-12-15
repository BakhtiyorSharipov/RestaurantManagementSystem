using MediatR;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetActiveKitchenOrders;

public record GetActiveKitchenOrdersQuery
    : IRequest<List<KitchenOrderResponse>>;
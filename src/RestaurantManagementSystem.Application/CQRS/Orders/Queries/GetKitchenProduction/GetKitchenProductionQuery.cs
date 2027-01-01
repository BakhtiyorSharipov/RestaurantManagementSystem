using MediatR;
using RestaurantManagementSystem.Application.Responses.Orders;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetKitchenProduction;

/// <summary>How much of each kitchen product today's paid orders need, e.g. "Strips: 42.5 kg".</summary>
public record GetKitchenProductionQuery : IRequest<List<KitchenProductionResponse>>;

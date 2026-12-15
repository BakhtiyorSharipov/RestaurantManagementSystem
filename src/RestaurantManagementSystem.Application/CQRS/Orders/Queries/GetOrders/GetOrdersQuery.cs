using MediatR;
using RestaurantManagementSystem.Application.Requests.Common;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetOrders;

public record GetOrdersQuery(
    PaginationRequest Pagination,
    OrderStatus? Status,
    OrderType? OrderType,
    DateOnly? StartDate,
    DateOnly? EndDate,
    string? Search)
    : IRequest<PaginationResponse<OrderListItemResponse>>;
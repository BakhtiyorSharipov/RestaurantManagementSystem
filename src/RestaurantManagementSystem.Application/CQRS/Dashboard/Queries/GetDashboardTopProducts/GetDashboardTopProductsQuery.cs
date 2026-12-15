using MediatR;
using RestaurantManagementSystem.Application.Requests.Dashboard;
using RestaurantManagementSystem.Application.Responses.Dashboard;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardTopProducts;

public record GetDashboardTopProductsQuery(
    GetDashboardTopProductsRequest Request)
    : IRequest<DashboardTopProductsDto>;
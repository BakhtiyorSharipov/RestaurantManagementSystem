using MediatR;
using RestaurantManagementSystem.Application.Requests.Dashboard;
using RestaurantManagementSystem.Application.Responses.Dashboard;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardSalesTrend;

public record GetDashboardSalesTrendQuery(
    GetDashboardSalesTrendRequest Request)
    : IRequest<DashboardSalesTrendDto>;
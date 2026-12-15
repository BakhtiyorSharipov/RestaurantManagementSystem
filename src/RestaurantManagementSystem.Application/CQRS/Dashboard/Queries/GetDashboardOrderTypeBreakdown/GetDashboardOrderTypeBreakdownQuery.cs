using MediatR;
using RestaurantManagementSystem.Application.Requests.Dashboard;
using RestaurantManagementSystem.Application.Responses.Dashboard;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardOrderTypeBreakdown;

public record GetDashboardOrderTypeBreakdownQuery(
    GetDashboardOrderTypeBreakdownRequest Request)
    : IRequest<DashboardOrderTypeBreakdownDto>;
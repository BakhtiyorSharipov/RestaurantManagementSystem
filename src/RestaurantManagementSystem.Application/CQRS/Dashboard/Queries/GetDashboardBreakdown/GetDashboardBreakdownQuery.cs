using MediatR;
using RestaurantManagementSystem.Application.Requests.Dashboard;
using RestaurantManagementSystem.Application.Responses.Dashboard;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardBreakdown;

public record GetDashboardBreakdownQuery(
    GetDashboardBreakdownRequest Request)
    : IRequest<DashboardBreakdownDto>;
using MediatR;
using RestaurantManagementSystem.Application.Requests.Dashboard;
using RestaurantManagementSystem.Application.Responses.Dashboard;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardOrderStatistics;

public record GetDashboardOrderStatisticsQuery(
    GetDashboardOrderStatisticsRequest Request)
    : IRequest<DashboardOrderStatisticsDto>;
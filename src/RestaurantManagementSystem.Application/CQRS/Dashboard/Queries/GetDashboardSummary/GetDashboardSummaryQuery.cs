using MediatR;
using RestaurantManagementSystem.Application.Requests.Dashboard;
using RestaurantManagementSystem.Application.Responses.Dashboard;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardSummary;

public record GetDashboardSummaryQuery(GetDashboardSummaryRequest Request)
    : IRequest<DashboardSummaryDto>;
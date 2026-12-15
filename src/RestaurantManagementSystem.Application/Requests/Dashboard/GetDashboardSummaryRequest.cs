using RestaurantManagementSystem.Application.Enums;

namespace RestaurantManagementSystem.Application.Requests.Dashboard;

public record GetDashboardSummaryRequest(DashboardPeriod Period);
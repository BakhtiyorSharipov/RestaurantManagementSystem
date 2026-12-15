using RestaurantManagementSystem.Application.Enums;

namespace RestaurantManagementSystem.Application.Requests.Dashboard;

public record GetDashboardTopProductsRequest(
    DashboardPeriod Period,
    int Limit = 10);
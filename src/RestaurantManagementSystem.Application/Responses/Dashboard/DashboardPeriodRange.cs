namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record DashboardPeriodRange(
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc);
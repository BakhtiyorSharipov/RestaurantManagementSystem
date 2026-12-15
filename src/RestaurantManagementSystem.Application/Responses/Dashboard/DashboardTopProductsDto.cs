namespace RestaurantManagementSystem.Application.Responses.Dashboard;

public record DashboardTopProductsDto(
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    List<TopSellingProductDto> Products);
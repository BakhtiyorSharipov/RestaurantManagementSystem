namespace RestaurantManagementSystem.Application.Responses.Reports;

public record ProfitLossReportDto(
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    decimal Revenue,
    decimal CostOfGoodsSold,
    decimal GrossProfit,
    decimal TotalExpenses,
    decimal NetProfit);
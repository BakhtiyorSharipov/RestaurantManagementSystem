using RestaurantManagementSystem.Application.Requests.Common;

namespace RestaurantManagementSystem.Application.Requests.Expenses;

public record GetExpensesRequest : PaginationRequest
{
    public string? Search { get; init; }
    public Guid? ExpenseCategoryId { get; init; }
    public Guid? CreatedBy { get; init; }
    public DateTimeOffset? StartDate { get; init; }
    public DateTimeOffset? EndDate { get; init; }
    public decimal? MinAmount { get; init; }
    public decimal? MaxAmount { get; init; }
}
using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardSummary;

public class GetDashboardSummaryQueryValidator
    : AbstractValidator<GetDashboardSummaryQuery>
{
    public GetDashboardSummaryQueryValidator()
    {
        RuleFor(x => x.Request)
            .NotNull();

        RuleFor(x => x.Request.Period)
            .IsInEnum();
    }
}
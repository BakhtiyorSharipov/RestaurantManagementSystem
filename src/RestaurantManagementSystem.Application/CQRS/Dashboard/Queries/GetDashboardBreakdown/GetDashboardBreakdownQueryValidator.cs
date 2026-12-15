using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardBreakdown;

public class GetDashboardBreakdownQueryValidator
    : AbstractValidator<GetDashboardBreakdownQuery>
{
    public GetDashboardBreakdownQueryValidator()
    {
        RuleFor(x => x.Request)
            .NotNull();

        RuleFor(x => x.Request.Period)
            .IsInEnum();
    }
}
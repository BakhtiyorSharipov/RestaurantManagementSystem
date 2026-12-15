using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardOrderTypeBreakdown;

public class GetDashboardOrderTypeBreakdownQueryValidator
    : AbstractValidator<GetDashboardOrderTypeBreakdownQuery>
{
    public GetDashboardOrderTypeBreakdownQueryValidator()
    {
        RuleFor(x => x.Request)
            .NotNull();

        RuleFor(x => x.Request.Period)
            .IsInEnum();
    }
}
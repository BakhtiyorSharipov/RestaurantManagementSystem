using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardSalesTrend;

public class GetDashboardSalesTrendQueryValidator
    : AbstractValidator<GetDashboardSalesTrendQuery>
{
    public GetDashboardSalesTrendQueryValidator()
    {
        RuleFor(x => x.Request)
            .NotNull();

        RuleFor(x => x.Request.Period)
            .IsInEnum();
    }
}
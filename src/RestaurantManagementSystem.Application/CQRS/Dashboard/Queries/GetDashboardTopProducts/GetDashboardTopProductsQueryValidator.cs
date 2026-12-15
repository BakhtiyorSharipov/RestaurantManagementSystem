using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardTopProducts;

public class GetDashboardTopProductsQueryValidator
    : AbstractValidator<GetDashboardTopProductsQuery>
{
    public GetDashboardTopProductsQueryValidator()
    {
        RuleFor(x => x.Request)
            .NotNull();

        RuleFor(x => x.Request.Period)
            .IsInEnum();

        RuleFor(x => x.Request.Limit)
            .InclusiveBetween(1, 50);
    }
}
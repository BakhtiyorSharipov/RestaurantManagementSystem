using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Queries.GetCategories;

public class GetCategoriesValidator : AbstractValidator<GetCategoriesQuery>
{
    public GetCategoriesValidator()
    {
        RuleFor(x => x.Request.Page)
            .GreaterThan(0);

        RuleFor(x => x.Request.PageSize)
            .GreaterThan(0)
            .LessThanOrEqualTo(100);

        RuleFor(x => x.Request.Search)
            .MaximumLength(100);
    }
}
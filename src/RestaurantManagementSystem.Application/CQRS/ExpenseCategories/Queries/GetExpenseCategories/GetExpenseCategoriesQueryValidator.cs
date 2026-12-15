using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Queries.GetExpenseCategories;

public class GetExpenseCategoriesQueryValidator
    : AbstractValidator<GetExpenseCategoriesQuery>
{
    public GetExpenseCategoriesQueryValidator()
    {
        RuleFor(x => x.Request.Page)
            .GreaterThan(0);

        RuleFor(x => x.Request.PageSize)
            .GreaterThan(0)
            .LessThanOrEqualTo(100);

        RuleFor(x => x.Request.Search)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.Request.Search));
    }
}
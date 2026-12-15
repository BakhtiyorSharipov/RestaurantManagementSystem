using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Queries.GetExpenseCategoryById;

public class GetExpenseCategoryByIdQueryValidator
    : AbstractValidator<GetExpenseCategoryByIdQuery>
{
    public GetExpenseCategoryByIdQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Queries.GetExpenseById;

public class GetExpenseByIdQueryValidator
    : AbstractValidator<GetExpenseByIdQuery>
{
    public GetExpenseByIdQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
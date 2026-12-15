using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Commands.CreateExpense;

public class CreateExpenseCommandValidator
    : AbstractValidator<CreateExpenseCommand>
{
    public CreateExpenseCommandValidator()
    {
        RuleFor(x => x.Request)
            .NotNull();

        RuleFor(x => x.Request.ExpenseCategoryId)
            .NotEmpty();

        RuleFor(x => x.Request.Amount)
            .GreaterThan(0)
            .PrecisionScale(18, 2, false);

        RuleFor(x => x.Request.Description)
            .MaximumLength(500);
    }
}
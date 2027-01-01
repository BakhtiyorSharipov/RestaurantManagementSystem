using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Commands.UpdateExpense;

public class UpdateExpenseCommandValidator : AbstractValidator<UpdateExpenseCommand>
{
    public UpdateExpenseCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();

        RuleFor(x => x.Request.ExpenseCategoryId)
            .NotEmpty();

        RuleFor(x => x.Request.Amount)
            .GreaterThan(0)
            .PrecisionScale(18, 2, false);

        RuleFor(x => x.Request.Description)
            .MaximumLength(500);

        RuleFor(x => x.Request.SpentOn)
            .Must(ExpenseDates.IsAllowed)
            .WithMessage(ExpenseDates.Message);
    }
}

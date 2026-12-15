using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.UpdateExpenseCategory;

public class UpdateExpenseCategoryCommandValidator
    : AbstractValidator<UpdateExpenseCategoryCommand>
{
    public UpdateExpenseCategoryCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();

        RuleFor(x => x.Request)
            .NotNull();

        RuleFor(x => x.Request.Name)
            .NotEmpty()
            .MaximumLength(100);
    }
}
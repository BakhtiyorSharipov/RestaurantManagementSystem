using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.CreateExpenseCategory;

public class CreateExpenseCategoryCommandValidator
    : AbstractValidator<CreateExpenseCategoryCommand>
{
    public CreateExpenseCategoryCommandValidator()
    {
        RuleFor(x => x.Request.Name)
            .NotEmpty()
            .MaximumLength(100);
    }
}
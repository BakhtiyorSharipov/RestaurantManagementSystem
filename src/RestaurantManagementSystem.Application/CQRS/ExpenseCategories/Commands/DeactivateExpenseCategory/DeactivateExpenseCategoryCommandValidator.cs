using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.DeactivateExpenseCategory;

public class DeactivateExpenseCategoryCommandValidator
    : AbstractValidator<DeactivateExpenseCategoryCommand>
{
    public DeactivateExpenseCategoryCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
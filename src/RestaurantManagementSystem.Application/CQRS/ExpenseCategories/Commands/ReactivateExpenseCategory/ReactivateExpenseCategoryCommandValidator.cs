using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.ReactivateExpenseCategory;

public class ReactivateExpenseCategoryCommandValidator
    : AbstractValidator<ReactivateExpenseCategoryCommand>
{
    public ReactivateExpenseCategoryCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Commands.ReactivateCategory;

public class ReactivateCategoryCommandValidator
    : AbstractValidator<ReactivateCategoryCommand>
{
    public ReactivateCategoryCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
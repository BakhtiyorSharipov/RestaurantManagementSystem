using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Commands.DeactivateCategory;

public class DeactivateCategoryCommandValidator
    : AbstractValidator<DeactivateCategoryCommand>
{
    public DeactivateCategoryCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
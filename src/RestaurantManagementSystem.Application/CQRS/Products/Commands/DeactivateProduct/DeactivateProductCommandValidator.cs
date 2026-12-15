using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.DeactivateProduct;

public class DeactivateProductCommandValidator
    : AbstractValidator<DeactivateProductCommand>
{
    public DeactivateProductCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
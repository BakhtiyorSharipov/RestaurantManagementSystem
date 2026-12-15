using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.ReactivateProduct;

public class ReactivateProductCommandValidator
    : AbstractValidator<ReactivateProductCommand>
{
    public ReactivateProductCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
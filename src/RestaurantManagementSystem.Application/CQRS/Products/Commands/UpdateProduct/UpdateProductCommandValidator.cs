using FluentValidation;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.UpdateProduct;

public class UpdateProductCommandValidator
    : AbstractValidator<UpdateProductCommand>
{
    public UpdateProductCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();

        RuleFor(x => x.Request.CategoryId)
            .NotEmpty();

        RuleFor(x => x.Request.Name)
            .NotEmpty()
            .MaximumLength(150);

        RuleFor(x => x.Request.Price)
            .GreaterThan(0);

        RuleFor(x => x.Request.UnitCost)
            .GreaterThanOrEqualTo(0);
        
        RuleFor(x => x.Request)
            .Must(request => request.Image is null || !request.RemoveImage)
            .WithMessage("You cannot upload and remove an image at the same time.");
        
        RuleForEach(x => x.Request.Options)
            .ChildRules(option =>
            {
                option.RuleFor(x => x.Name)
                    .NotEmpty()
                    .MaximumLength(150);

                option.RuleFor(x => x.Type)
                    .IsInEnum();

                option.RuleFor(x => x.AdditionalPrice)
                    .GreaterThanOrEqualTo(0);

                option.RuleFor(x => x.AdditionalPrice)
                    .Equal(0)
                    .When(x => x.Type == ProductOptionType.Remove);
            });
    }
}
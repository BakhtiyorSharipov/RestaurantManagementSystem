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

        RuleFor(x => x.Request.Unit)
            .IsInEnum();

        // Whole numbers for pieces, portions and boxes; up to 3 decimals for kg, g and litres.
        RuleFor(x => x.Request.QuickAmounts)
            .Must((command, value) => Services.SalesUnits.TryParseAmounts(value, command.Request.Unit, out _))
            .WithMessage($"Up to {Services.SalesUnits.MaxQuickAmounts} positive amounts that fit the unit, separated by commas.")
            .MaximumLength(100);

        RuleFor(x => x.Request.Name)
            .NotEmpty()
            .MaximumLength(150);

        RuleFor(x => x.Request.Price)
            .GreaterThan(0)
            .PrecisionScale(18, 2, true);

        RuleFor(x => x.Request.UnitCost)
            .GreaterThanOrEqualTo(0)
            .PrecisionScale(18, 2, true);

        // The database allows each option name once per type for a product.
        RuleFor(x => x.Request.Options)
            .Must(options => options == null || options
                .GroupBy(option => ((option.Name ?? string.Empty).Trim().ToUpperInvariant(), option.Type))
                .All(group => group.Count() == 1))
            .WithMessage("Each option name can be used only once per option type.");
        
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
                    .GreaterThanOrEqualTo(0)
                    .PrecisionScale(18, 2, true);

                option.RuleFor(x => x.AdditionalPrice)
                    .Equal(0)
                    .When(x => x.Type == ProductOptionType.Remove);
            });
    }
}
using FluentValidation;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Application.Services.Products;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.UpdateCombo;

public class UpdateComboCommandValidator : AbstractValidator<UpdateComboCommand>
{
    public UpdateComboCommandValidator()
    {
        RuleFor(x => x.ProductId)
            .NotEmpty();

        RuleFor(x => x.Request.Items)
            .Must(items => items == null || items.Count <= ComboMenu.MaxItems)
            .WithMessage($"A combo can have at most {ComboMenu.MaxItems} fixed items.")
            .Must(items => items == null || items.Select(x => x.ProductId).Distinct().Count() == items.Count)
            .WithMessage("Each product can be a fixed item once; use the amount for more.");

        RuleForEach(x => x.Request.Items)
            .ChildRules(item =>
            {
                item.RuleFor(x => x.ProductId).NotEmpty();
                item.RuleFor(x => x.Quantity)
                    .GreaterThan(0)
                    .LessThanOrEqualTo(SalesUnits.MaxQuantity)
                    .PrecisionScale(18, 3, true);
            });

        RuleFor(x => x.Request.Groups)
            .Must(groups => groups == null || groups.Count <= ComboMenu.MaxGroups)
            .WithMessage($"A combo can have at most {ComboMenu.MaxGroups} choice groups.")
            .Must(groups => groups == null || groups
                .GroupBy(x => (x.Name ?? string.Empty).Trim().ToUpperInvariant())
                .All(x => x.Count() == 1))
            .WithMessage("Each choice group needs its own name.");

        RuleForEach(x => x.Request.Groups)
            .ChildRules(group =>
            {
                group.RuleFor(x => x.Name)
                    .NotEmpty()
                    .MaximumLength(100);

                group.RuleFor(x => x.Choices)
                    .NotEmpty()
                    .WithMessage("A choice group needs at least one choice.")
                    .Must(choices => choices == null || choices.Count <= ComboMenu.MaxChoicesPerGroup)
                    .WithMessage($"A choice group can have at most {ComboMenu.MaxChoicesPerGroup} choices.")
                    .Must(choices => choices == null || choices.Select(x => x.ProductId).Distinct().Count() == choices.Count)
                    .WithMessage("Each product can be a choice once per group.");

                group.RuleFor(x => x.MinChoices)
                    .GreaterThanOrEqualTo(0)
                    .LessThanOrEqualTo(x => x.MaxChoices)
                    .WithMessage("The minimum cannot be more than the maximum.");

                group.RuleFor(x => x.MaxChoices)
                    .GreaterThanOrEqualTo(1)
                    .Must((g, max) => g.Choices == null || max <= g.Choices.Count)
                    .WithMessage("The maximum cannot be more than the number of choices.");

                group.RuleForEach(x => x.Choices)
                    .ChildRules(choice =>
                    {
                        choice.RuleFor(x => x.ProductId).NotEmpty();
                        choice.RuleFor(x => x.Quantity)
                            .GreaterThan(0)
                            .LessThanOrEqualTo(SalesUnits.MaxQuantity)
                            .PrecisionScale(18, 3, true);
                        choice.RuleFor(x => x.ExtraPrice)
                            .GreaterThanOrEqualTo(0)
                            .PrecisionScale(18, 2, true);
                    });
            });
    }
}

using FluentValidation;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;

public class CreateOrderCommandValidator
    : AbstractValidator<CreateOrderCommand>
{
    public const int MaxItems = 100;
    public const int MaxQuantity = 1000;

    public CreateOrderCommandValidator()
    {
        RuleFor(x => x.Request.OrderType)
            .IsInEnum();

        // Limits match the database columns, so bad input is a 400 instead of a database error.
        RuleFor(x => x.Request.Items)
            .NotEmpty()
            .Must(items => items == null || items.Count <= MaxItems)
            .WithMessage($"An order can have at most {MaxItems} lines.");

        RuleFor(x => x.Request.CustomerName)
            .MaximumLength(150);

        RuleFor(x => x.Request.CustomerPhone)
            .MaximumLength(30);

        RuleFor(x => x.Request.DeliveryAddress)
            .MaximumLength(500);

        RuleFor(x => x.Request.DeliveryInstructions)
            .MaximumLength(500);

        RuleForEach(x => x.Request.Items)
            .ChildRules(item =>
            {
                item.RuleFor(x => x.ProductId)
                    .NotEmpty();

                item.RuleFor(x => x.Quantity)
                    .GreaterThan(0)
                    .LessThanOrEqualTo(MaxQuantity);

                item.RuleFor(x => x.Options)
                    .Must(options =>
                        options == null ||
                        options.All(option =>
                            option.ProductOptionId != Guid.Empty))
                    .WithMessage("Product option ID cannot be empty.");

                item.RuleFor(x => x.Options)
                    .Must(options =>
                        options == null ||
                        options.Select(option => option.ProductOptionId)
                            .Distinct()
                            .Count() == options.Count)
                    .WithMessage("Duplicate product options are not allowed.");
            });

        When(x => x.Request.OrderType == OrderType.Delivery, () =>
        {
            RuleFor(x => x.Request.DeliveryAddress)
                .NotEmpty();
        });
    }
}
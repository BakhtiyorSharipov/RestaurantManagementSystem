using FluentValidation;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;

public class CreateOrderCommandValidator
    : AbstractValidator<CreateOrderCommand>
{
    public const int MaxItems = OrderLineValidator.MaxLines;
    public const decimal MaxQuantity = OrderLineValidator.MaxQuantity;

    public CreateOrderCommandValidator()
    {
        RuleFor(x => x.Request.OrderType)
            .IsInEnum();

        // Limits match the database columns, so bad input is a 400 instead of a database error.
        RuleFor(x => x.Request.Items)
            .NotEmpty()
            .Must(items => items == null || items.Count <= MaxItems)
            .WithMessage($"An order can have at most {MaxItems} lines.");

        RuleForEach(x => x.Request.Items)
            .SetValidator(new OrderLineValidator());

        RuleFor(x => x.Request.CustomerName)
            .MaximumLength(150);

        RuleFor(x => x.Request.CustomerPhone)
            .MaximumLength(30);

        RuleFor(x => x.Request.DeliveryAddress)
            .MaximumLength(500);

        RuleFor(x => x.Request.DeliveryInstructions)
            .MaximumLength(500);

        RuleFor(x => x.Request.TableNumber)
            .MaximumLength(20);

        // With a regular customer, an empty address is taken from the customer (checked when saving).
        When(x => x.Request.OrderType == OrderType.Delivery && x.Request.CustomerId == null, () =>
        {
            RuleFor(x => x.Request.DeliveryAddress)
                .NotEmpty();
        });
    }
}

/// <summary>Checks one order line; shared by creating an order and changing its lines.</summary>
public class OrderLineValidator : AbstractValidator<CreateOrderItemRequest>
{
    public const int MaxLines = 100;
    // Whole-number and decimal rules per unit are checked when the line is priced.
    public const decimal MaxQuantity = Services.SalesUnits.MaxQuantity;

    public OrderLineValidator()
    {
        RuleFor(x => x.ProductId)
            .NotEmpty();

        RuleFor(x => x.Quantity)
            .GreaterThan(0)
            .LessThanOrEqualTo(MaxQuantity)
            .PrecisionScale(18, 3, true);

        RuleFor(x => x.Note)
            .MaximumLength(200);

        RuleFor(x => x.Options)
            .Must(options =>
                options == null ||
                options.All(option => option.ProductOptionId != Guid.Empty))
            .WithMessage("Product option ID cannot be empty.");

        RuleFor(x => x.Options)
            .Must(options =>
                options == null ||
                options.Select(option => option.ProductOptionId).Distinct().Count() == options.Count)
            .WithMessage("Duplicate product options are not allowed.");

        RuleFor(x => x.ComboChoices)
            .Must(choices => choices == null || (choices.Count <= 100 && !choices.Contains(Guid.Empty)))
            .WithMessage("Combo choices are invalid.")
            .Must(choices => choices == null || choices.Distinct().Count() == choices.Count)
            .WithMessage("The same combo choice cannot be picked twice.");
    }
}

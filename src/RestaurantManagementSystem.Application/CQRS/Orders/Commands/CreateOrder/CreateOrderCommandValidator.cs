using FluentValidation;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;

public class CreateOrderCommandValidator
    : AbstractValidator<CreateOrderCommand>
{
    public CreateOrderCommandValidator()
    {
        RuleFor(x => x.Request.OrderType)
            .IsInEnum();

        RuleFor(x => x.Request.Items)
            .NotEmpty();

        RuleForEach(x => x.Request.Items)
            .ChildRules(item =>
            {
                item.RuleFor(x => x.ProductId)
                    .NotEmpty();

                item.RuleFor(x => x.Quantity)
                    .GreaterThan(0);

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
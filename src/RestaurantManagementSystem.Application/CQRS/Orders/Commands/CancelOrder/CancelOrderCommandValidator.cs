using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.CancelOrder;

public class CancelOrderCommandValidator
    : AbstractValidator<CancelOrderCommand>
{
    public CancelOrderCommandValidator()
    {
        RuleFor(x => x.OrderId)
            .NotEmpty();

        RuleFor(x => x.Request.CancellationReason)
            .MaximumLength(500);
    }
}
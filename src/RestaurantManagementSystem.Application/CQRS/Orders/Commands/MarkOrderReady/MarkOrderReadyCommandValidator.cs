using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.MarkOrderReady;

public class MarkOrderReadyCommandValidator
    : AbstractValidator<MarkOrderReadyCommand>
{
    public MarkOrderReadyCommandValidator()
    {
        RuleFor(x => x.OrderId)
            .NotEmpty();
    }
}
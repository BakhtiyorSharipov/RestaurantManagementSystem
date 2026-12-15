using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.CompleteOrder;

public class CompleteOrderCommandValidator
    : AbstractValidator<CompleteOrderCommand>
{
    public CompleteOrderCommandValidator()
    {
        RuleFor(x => x.OrderId)
            .NotEmpty();
    }
}
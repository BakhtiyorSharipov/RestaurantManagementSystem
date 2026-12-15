using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.ConfirmPayment;

public class ConfirmPaymentCommandValidator
    : AbstractValidator<ConfirmPaymentCommand>
{
    public ConfirmPaymentCommandValidator()
    {
        RuleFor(x => x.OrderId)
            .NotEmpty();

        RuleFor(x => x.Request.TransactionReference)
            .MaximumLength(200);
    }
}
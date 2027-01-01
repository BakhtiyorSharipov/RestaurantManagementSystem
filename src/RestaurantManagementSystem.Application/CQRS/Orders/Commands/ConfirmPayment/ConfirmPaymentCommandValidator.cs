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
            .MaximumLength(150);

        RuleFor(x => x.Request.AmountReceived)
            .GreaterThan(0)
            .LessThanOrEqualTo(10_000_000)
            .PrecisionScale(18, 2, true)
            .When(x => x.Request.AmountReceived.HasValue);
    }
}
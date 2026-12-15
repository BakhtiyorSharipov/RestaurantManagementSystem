using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.SelectPaymentMethod;

public class SelectPaymentMethodCommandValidator
    : AbstractValidator<SelectPaymentMethodCommand>
{
    public SelectPaymentMethodCommandValidator()
    {
        RuleFor(x => x.OrderId)
            .NotEmpty();

        RuleFor(x => x.Request.Method)
            .IsInEnum();
    }
}
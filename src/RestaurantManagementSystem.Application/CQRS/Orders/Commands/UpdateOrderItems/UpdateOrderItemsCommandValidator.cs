using FluentValidation;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Commands.UpdateOrderItems;

public class UpdateOrderItemsCommandValidator : AbstractValidator<UpdateOrderItemsCommand>
{
    public UpdateOrderItemsCommandValidator()
    {
        RuleFor(x => x.OrderId)
            .NotEmpty();

        RuleFor(x => x.Request.Items)
            .NotEmpty()
            .Must(items => items == null || items.Count <= OrderLineValidator.MaxLines)
            .WithMessage($"An order can have at most {OrderLineValidator.MaxLines} lines.");

        RuleForEach(x => x.Request.Items)
            .SetValidator(new OrderLineValidator());
    }
}

using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.UpdateEmployee;

public class UpdateEmployeeValidator : AbstractValidator<UpdateEmployeeCommand>
{
    public UpdateEmployeeValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();

        RuleFor(x => x.Request.Username)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.Request.FullName)
            .NotEmpty()
            .MaximumLength(200);
    }
}
using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.ResetEmployeePassword;

public class ResetEmployeePasswordValidator : AbstractValidator<ResetEmployeePasswordCommand>
{
    public ResetEmployeePasswordValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();

        RuleFor(x => x.Request.NewPassword)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(128);
    }
}
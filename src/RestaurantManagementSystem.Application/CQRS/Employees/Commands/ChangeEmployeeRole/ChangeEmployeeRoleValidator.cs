using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.ChangeEmployeeRole;

public class ChangeEmployeeRoleValidator : AbstractValidator<ChangeEmployeeRoleCommand>
{
    public ChangeEmployeeRoleValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();

        RuleFor(x => x.Request.Role)
            .IsInEnum();
    }
}
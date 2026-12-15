using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.DeactivateEmployee;

public class DeactivateEmployeeValidator : AbstractValidator<DeactivateEmployeeCommand>
{
    public DeactivateEmployeeValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
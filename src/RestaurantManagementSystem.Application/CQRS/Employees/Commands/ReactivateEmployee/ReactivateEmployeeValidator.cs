using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Commands.ReactivateEmployee;

public class ReactivateEmployeeValidator : AbstractValidator<ReactivateEmployeeCommand>
{
    public ReactivateEmployeeValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Queries.GetEmployeeById;

public class GetEmployeeByIdValidator : AbstractValidator<GetEmployeeByIdQuery>
{
    public GetEmployeeByIdValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
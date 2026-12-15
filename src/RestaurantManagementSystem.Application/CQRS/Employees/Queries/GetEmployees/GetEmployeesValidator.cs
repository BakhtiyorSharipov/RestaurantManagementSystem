using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Employees.Queries.GetEmployees;

public class GetEmployeesValidator : AbstractValidator<GetEmployeesQuery>
{
    public GetEmployeesValidator()
    {
        RuleFor(x => x.Request.Page)
            .GreaterThan(0);

        RuleFor(x => x.Request.PageSize)
            .GreaterThan(0)
            .LessThanOrEqualTo(100);

        RuleFor(x => x.Request.Search)
            .MaximumLength(100);

        RuleFor(x => x.Request.Role)
            .IsInEnum()
            .When(x => x.Request.Role.HasValue);
    }
}
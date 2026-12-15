using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Expenses.Queries.GetExpenses;

public class GetExpensesQueryValidator : AbstractValidator<GetExpensesQuery>
{
    public GetExpensesQueryValidator()
    {
        RuleFor(x => x.Request)
            .NotNull();

        RuleFor(x => x.Request.Page)
            .GreaterThan(0);

        RuleFor(x => x.Request.PageSize)
            .GreaterThan(0)
            .LessThanOrEqualTo(100);

        RuleFor(x => x.Request.Search)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.Request.Search));

        RuleFor(x => x.Request.ExpenseCategoryId)
            .Must(x => x == null || x != Guid.Empty);

        RuleFor(x => x.Request.CreatedBy)
            .Must(x => x == null || x != Guid.Empty);

        RuleFor(x => x.Request.MinAmount)
            .GreaterThanOrEqualTo(0)
            .When(x => x.Request.MinAmount.HasValue);

        RuleFor(x => x.Request.MaxAmount)
            .GreaterThan(0)
            .When(x => x.Request.MaxAmount.HasValue);

        RuleFor(x => x.Request)
            .Must(x => !x.MinAmount.HasValue ||
                       !x.MaxAmount.HasValue ||
                       x.MinAmount <= x.MaxAmount)
            .WithMessage("Minimum amount cannot exceed maximum amount.");

        RuleFor(x => x.Request)
            .Must(x => !x.StartDate.HasValue ||
                       !x.EndDate.HasValue ||
                       x.StartDate <= x.EndDate)
            .WithMessage("Start date cannot be later than end date.");
    }
}
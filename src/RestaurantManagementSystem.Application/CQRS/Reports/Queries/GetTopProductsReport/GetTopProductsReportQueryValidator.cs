using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetTopProductsReport;

public class GetTopProductsReportQueryValidator
    : AbstractValidator<GetTopProductsReportQuery>
{
    public GetTopProductsReportQueryValidator()
    {
        RuleFor(x => x.Request)
            .NotNull();

        RuleFor(x => x.Request.DateRange)
            .NotNull()
            .When(x => true);

        When(x => x.Request?.DateRange is not null, () =>
        {
            RuleFor(x => x.Request.DateRange.FromDate)
                .NotEmpty();

            RuleFor(x => x.Request.DateRange.ToDate)
                .NotEmpty();

            RuleFor(x => x.Request.DateRange)
                .Must(x => x.FromDate <= x.ToDate)
                .WithMessage("FromDate cannot be later than ToDate.");
        });

        RuleFor(x => x.Request.Limit)
            .InclusiveBetween(1, 100)
            .When(x => true);
    }
}
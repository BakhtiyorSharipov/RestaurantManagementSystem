using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetProfitLossReport;

public class GetProfitLossReportQueryValidator
    : AbstractValidator<GetProfitLossReportQuery>
{
    public GetProfitLossReportQueryValidator()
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
    }
}
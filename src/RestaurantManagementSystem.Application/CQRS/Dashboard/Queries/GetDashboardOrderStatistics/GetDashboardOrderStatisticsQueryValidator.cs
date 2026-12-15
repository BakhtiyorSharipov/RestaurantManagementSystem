using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Dashboard.Queries.GetDashboardOrderStatistics;

public class GetDashboardOrderStatisticsQueryValidator
    : AbstractValidator<GetDashboardOrderStatisticsQuery>
{
    public GetDashboardOrderStatisticsQueryValidator()
    {
        RuleFor(x => x.Request)
            .NotNull();

        RuleFor(x => x.Request.Period)
            .IsInEnum();
    }
}
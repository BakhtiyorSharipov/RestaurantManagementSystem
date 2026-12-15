using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Categories.Queries.GetCategoryById;

public class GetCategoryByIdValidator : AbstractValidator<GetCategoryByIdQuery>
{
    public GetCategoryByIdValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
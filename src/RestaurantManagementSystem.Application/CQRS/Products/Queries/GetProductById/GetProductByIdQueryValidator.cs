using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Products.Queries.GetProductById;

public class GetProductByIdQueryValidator
    : AbstractValidator<GetProductByIdQuery>
{
    public GetProductByIdQueryValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty();
    }
}
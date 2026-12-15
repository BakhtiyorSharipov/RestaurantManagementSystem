using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Products.Queries.GetProducts;

public class GetProductsQueryValidator : AbstractValidator<GetProductsQuery>
{
    public GetProductsQueryValidator()
    {
        RuleFor(x => x.Request.Page)
            .GreaterThan(0);

        RuleFor(x => x.Request.PageSize)
            .GreaterThan(0)
            .LessThanOrEqualTo(100);

        RuleFor(x => x.Request.Search)
            .MaximumLength(150);

        RuleFor(x => x.Request.CategoryId)
            .Must(x => x is null || x != Guid.Empty);

        RuleFor(x => x.Request.IsActive)
            .Must(x => x is null or true || x == false);

        RuleFor(x => x.Request.SendToKitchen)
            .Must(x => x is null || x == true || x == false);
    }
}
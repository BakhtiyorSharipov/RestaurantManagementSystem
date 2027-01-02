using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Services.Products;
using RestaurantManagementSystem.Application.Responses.Products;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Products.Queries.GetProductById;

public class GetProductByIdQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetProductByIdQuery, ProductDto>
{
    public async Task<ProductDto> Handle(
        GetProductByIdQuery query,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        var isManager =
            currentUser.Role == nameof(EmployeeRole.Admin) ||
            currentUser.Role == nameof(EmployeeRole.SystemAdmin);

        var isEmployee =
            currentUser.Role == nameof(EmployeeRole.Cashier) ||
            currentUser.Role == nameof(EmployeeRole.Cook);

        if (!isManager && !isEmployee)
        {
            throw new ForbiddenException(
                "You are not allowed to view products.");
        }

        var products = context.Products.AsNoTracking();

        if (isEmployee)
        {
            products = products.SellableOnly();
        }

        var productQuery = products
            .Where(x => x.Id == query.Id)
            .Join(
                context.Categories.AsNoTracking(),
                product => product.CategoryId,
                category => category.Id,
                (product, category) => new
                {
                    Product = product,
                    Category = category
                });

        if (isEmployee)
        {
            productQuery = productQuery.Where(
                x => x.Product.IsActive && x.Category.IsActive);
        }

        var result = await productQuery
            .Select(x => new ProductDto(
                x.Product.Id,
                x.Product.CategoryId,
                x.Category.Name,
                x.Product.Name,
                x.Product.Price,
                isEmployee ? 0 : x.Product.UnitCost,
                x.Product.SendToKitchen,
                x.Product.IsActive,
                x.Product.ImageUrl,
                x.Product.CreatedAtUtc,
                x.Product.UpdatedAtUtc,
                x.Product.Options
                    .Where(option => option.IsActive)
                    .OrderBy(option => option.Name)
                    .Select(option => new ProductOptionDto(
                        option.Id,
                        option.Name,
                        option.Type,
                        option.AdditionalPrice))
                    .ToList(),
                x.Product.Unit,
                // Parsed after the query (client side, in the final projection).
                Services.SalesUnits.ParseAmounts(x.Product.QuickAmounts, x.Product.Unit),
                x.Product.IsCombo))
            .FirstOrDefaultAsync(cancellationToken);

        if (result is null)
        {
            throw new KeyNotFoundException("Product not found.");
        }

        if (result.IsCombo)
        {
            result = result with
            {
                Combo = await ComboMenu.LoadAsync(context, result.Id, isEmployee, cancellationToken)
            };
        }

        return result;
    }
}
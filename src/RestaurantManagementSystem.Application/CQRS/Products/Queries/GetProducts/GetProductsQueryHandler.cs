using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Services.Products;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.Products;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Products.Queries.GetProducts;

public class GetProductsQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetProductsQuery, PaginationResponse<ProductListDto>>
{
    public async Task<PaginationResponse<ProductListDto>> Handle(
        GetProductsQuery query,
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

        var request = query.Request;

        var products = context.Products.AsNoTracking();

        if (isEmployee)
        {
            products = products.SellableOnly();
        }

        var productsQuery = products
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
            productsQuery = productsQuery.Where(
                x => x.Product.IsActive && x.Category.IsActive);
        }

        if (request.CategoryId.HasValue)
        {
            productsQuery = productsQuery.Where(
                x => x.Product.CategoryId == request.CategoryId.Value);
        }

        if (isManager && request.IsActive.HasValue)
        {
            productsQuery = productsQuery.Where(
                x => x.Product.IsActive == request.IsActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();

            productsQuery = productsQuery.Where(
                x => x.Product.Name.ToLower().Contains(search));
        }

        if (request.SendToKitchen.HasValue)
        {
            productsQuery = productsQuery.Where(
                x => x.Product.SendToKitchen == request.SendToKitchen.Value);
        }

        var totalCount = await productsQuery.CountAsync(cancellationToken);

        var items = await productsQuery
            .OrderBy(x => x.Category.Name)
            .ThenBy(x => x.Product.Name)
            .ThenBy(x => x.Product.Id)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(x => new ProductListDto(
                x.Product.Id,
                x.Product.CategoryId,
                x.Category.Name,
                x.Product.Name,
                x.Product.Price,
                x.Product.SendToKitchen,
                x.Product.IsActive,
                x.Product.ImageUrl,
                x.Product.CreatedAtUtc,
                x.Product.UpdatedAtUtc,
                x.Product.Unit,
                Services.SalesUnits.ParseAmounts(x.Product.QuickAmounts, x.Product.Unit),
                x.Product.IsCombo))
            .ToListAsync(cancellationToken);

        return new PaginationResponse<ProductListDto>(
            request.Page,
            request.PageSize,
            totalCount,
            items);
    }
}
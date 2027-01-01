using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Interfaces.Files;
using RestaurantManagementSystem.Application.Responses.Products;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.CreateProduct;

public class CreateProductCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider,
    IProductImageStorage imageStorage)
    : IRequestHandler<CreateProductCommand, ProductDto>
{
    public async Task<ProductDto> Handle(
        CreateProductCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new ForbiddenException(
                "You are not allowed to create products.");
        }

        var request = command.Request;

        var category = await context.Categories
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == request.CategoryId && x.IsActive,
                cancellationToken);

        if (category is null)
        {
            throw new KeyNotFoundException(
                "Active category not found.");
        }

        string? imageUrl = null;

        if (request.Image is not null)
        {
            imageUrl = await imageStorage.SaveAsync(
                request.Image,
                cancellationToken);
        }

        try
        {
            var productId = Guid.NewGuid();
            var now = DateTimeOffset.UtcNow;

            var product = new ProductEntity
            {
                Id = productId,
                CategoryId = category.Id,
                Name = request.Name.Trim(),
                Price = request.Price,
                UnitCost = request.UnitCost,
                SendToKitchen = request.SendToKitchen,
                Unit = request.Unit,
                QuickAmounts = Services.SalesUnits.JoinAmounts(
                    Services.SalesUnits.ParseAmounts(request.QuickAmounts, request.Unit)),
                IsActive = true,
                ImageUrl = imageUrl,
                CreatedAtUtc = now,

                Options = request.Options?
                    .Select(option => new ProductOptionEntity
                    {
                        Id = Guid.NewGuid(),
                        ProductId = productId,
                        Name = option.Name.Trim(),
                        Type = option.Type,
                        AdditionalPrice = option.AdditionalPrice,
                        IsActive = true,
                        CreatedAtUtc = now
                    })
                    .ToList() ?? []
            };

            await context.Products.AddAsync(
                product,
                cancellationToken);

            await context.SaveChangesAsync(cancellationToken);

            return new ProductDto(
                product.Id,
                product.CategoryId,
                category.Name,
                product.Name,
                product.Price,
                product.UnitCost,
                product.SendToKitchen,
                product.IsActive,
                product.ImageUrl,
                product.CreatedAtUtc,
                product.UpdatedAtUtc,
                product.Options
                    .Where(option => option.IsActive)
                    .Select(option => new ProductOptionDto(
                        option.Id,
                        option.Name,
                        option.Type,
                        option.AdditionalPrice))
                    .ToList(),
                product.Unit,
                Services.SalesUnits.ParseAmounts(product.QuickAmounts, product.Unit));
        }
        catch
        {
            if (imageUrl is not null)
            {
                try
                {
                    await imageStorage.DeleteAsync(
                        imageUrl,
                        CancellationToken.None);
                }
                catch
                {
                    // Preserve the original exception.
                }
            }

            throw;
        }
    }
}
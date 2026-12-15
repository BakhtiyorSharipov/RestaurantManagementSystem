using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Interfaces.Files;
using RestaurantManagementSystem.Application.Responses.Products;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Products.Commands.UpdateProduct;

public class UpdateProductCommandHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider,
    IProductImageStorage imageStorage)
    : IRequestHandler<UpdateProductCommand, ProductDto>
{
    public async Task<ProductDto> Handle(
        UpdateProductCommand command,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        if (currentUser.Role != nameof(EmployeeRole.SystemAdmin) &&
            currentUser.Role != nameof(EmployeeRole.Admin))
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to update products.");
        }

        var product = await context.Products
            .FirstOrDefaultAsync(
                x => x.Id == command.Id,
                cancellationToken);

        if (product is null)
        {
            throw new KeyNotFoundException("Product not found.");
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

        var oldImageUrl = product.ImageUrl;
        string? newImageUrl = null;

        if (request.Image is not null)
        {
            newImageUrl = await imageStorage.SaveAsync(
                request.Image,
                cancellationToken);
        }

        try
        {
            var now = DateTimeOffset.UtcNow;

            product.CategoryId = category.Id;
            product.Name = request.Name.Trim();
            product.Price = request.Price;
            product.UnitCost = request.UnitCost;
            product.SendToKitchen = request.SendToKitchen;
            product.UpdatedAtUtc = now;

            if (newImageUrl is not null)
            {
                product.ImageUrl = newImageUrl;
            }
            else if (request.RemoveImage)
            {
                product.ImageUrl = null;
            }

            if (request.ReplaceOptions)
            {
                var existingOptions = await context.ProductOptions
                    .Where(x => x.ProductId == product.Id)
                    .ToListAsync(cancellationToken);

                context.ProductOptions.RemoveRange(existingOptions);

                var newOptions = (request.Options ?? [])
                    .Select(option => new ProductOptionEntity
                    {
                        Id = Guid.CreateVersion7(),
                        ProductId = product.Id,
                        Name = option.Name.Trim(),
                        Type = option.Type,
                        AdditionalPrice = option.AdditionalPrice,
                        IsActive = true,
                        CreatedAtUtc = now
                    })
                    .ToList();

                await context.ProductOptions.AddRangeAsync(
                    newOptions,
                    cancellationToken);
            }

            
            await context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            if (newImageUrl is not null)
            {
                try
                {
                    await imageStorage.DeleteAsync(
                        newImageUrl,
                        CancellationToken.None);
                }
                catch
                {
                    // Preserve the original exception.
                }
            }

            throw;
        }

        if (oldImageUrl is not null &&
            (newImageUrl is not null || request.RemoveImage))
        {
            await imageStorage.DeleteAsync(
                oldImageUrl,
                CancellationToken.None);
        }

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
                .ToList());
    }
}
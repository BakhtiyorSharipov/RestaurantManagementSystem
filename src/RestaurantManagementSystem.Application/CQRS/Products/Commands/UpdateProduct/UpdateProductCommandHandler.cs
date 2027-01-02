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
            throw new ForbiddenException(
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

        if (product.IsCombo && request.Unit != SalesUnit.Piece)
        {
            throw new FluentValidation.ValidationException(new[]
            {
                new FluentValidation.Results.ValidationFailure("Unit", "A combo is sold by the piece.")
            });
        }

        // Amounts inside combos must still fit the new unit (0.3 kg cannot become 0.3 pieces).
        if (request.Unit != product.Unit)
        {
            var amountsInCombos = await context.ComboComponents
                .Where(x => x.ProductId == product.Id)
                .Select(x => x.Quantity)
                .ToListAsync(cancellationToken);

            if (amountsInCombos.Any(x => !Services.SalesUnits.IsValidQuantity(request.Unit, x)))
            {
                throw new FluentValidation.ValidationException(new[]
                {
                    new FluentValidation.Results.ValidationFailure(
                        "Unit",
                        "This product is in a combo with an amount that does not fit the new unit. Change the combo first.")
                });
            }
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
            product.Unit = request.Unit;
            product.QuickAmounts = Services.SalesUnits.JoinAmounts(
                Services.SalesUnits.ParseAmounts(request.QuickAmounts, request.Unit));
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

                // Keep the ID of an option that stays (same name and type), so cashier screens
                // that still show the old menu can order it until they refresh.
                var kept = new HashSet<Guid>();

                foreach (var option in request.Options ?? [])
                {
                    var name = option.Name.Trim();
                    var existing = existingOptions.FirstOrDefault(x =>
                        x.Type == option.Type &&
                        !kept.Contains(x.Id) &&
                        string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));

                    if (existing is not null)
                    {
                        existing.Name = name;
                        existing.AdditionalPrice = option.AdditionalPrice;
                        existing.IsActive = true;
                        kept.Add(existing.Id);
                        continue;
                    }

                    await context.ProductOptions.AddAsync(
                        new ProductOptionEntity
                        {
                            Id = Guid.CreateVersion7(),
                            ProductId = product.Id,
                            Name = name,
                            Type = option.Type,
                            AdditionalPrice = option.AdditionalPrice,
                            IsActive = true,
                            CreatedAtUtc = now
                        },
                        cancellationToken);
                }

                context.ProductOptions.RemoveRange(
                    existingOptions.Where(x => !kept.Contains(x.Id)));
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
            
            await context.ProductOptions
                .AsNoTracking()
                .Where(option => option.ProductId == product.Id && option.IsActive)
                .OrderBy(option => option.Type)
                .ThenBy(option => option.Name)
                .Select(option => new ProductOptionDto(
                    option.Id,
                    option.Name,
                    option.Type,
                    option.AdditionalPrice))
                .ToListAsync(cancellationToken),
            product.Unit,
            Services.SalesUnits.ParseAmounts(product.QuickAmounts, product.Unit),
            product.IsCombo,
            product.IsCombo
                ? await Services.Products.ComboMenu.LoadAsync(context, product.Id, forStaff: false, CancellationToken.None)
                : null);
    }
}
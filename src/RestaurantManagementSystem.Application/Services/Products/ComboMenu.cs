using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Requests.Products;
using RestaurantManagementSystem.Application.Responses.Products;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Services.Products;

/// <summary>Reads and saves what a combo holds.</summary>
public static class ComboMenu
{
    public const int MaxItems = 20;
    public const int MaxGroups = 10;
    public const int MaxChoicesPerGroup = 30;

    /// <summary>
    /// The combo's contents, or null for an ordinary product. For staff (<paramref name="forStaff"/>)
    /// choices that are off the menu are left out and costs are hidden.
    /// </summary>
    public static async Task<ComboDto?> LoadAsync(
        IRestaurantDbContext context,
        Guid comboProductId,
        bool forStaff,
        CancellationToken cancellationToken)
    {
        var groups = await context.ComboGroups
            .AsNoTracking()
            .Where(x => x.ComboProductId == comboProductId)
            .OrderBy(x => x.SortOrder)
            .ToListAsync(cancellationToken);

        var components = await context.ComboComponents
            .AsNoTracking()
            .Where(x => x.ComboProductId == comboProductId)
            .OrderBy(x => x.SortOrder)
            .Select(x => new
            {
                x.Id,
                x.GroupId,
                x.ProductId,
                x.ProductEntity.Name,
                x.Quantity,
                x.ProductEntity.Unit,
                x.ExtraPrice,
                x.ProductEntity.UnitCost,
                IsAvailable = x.ProductEntity.IsActive && x.ProductEntity.CategoryEntity.IsActive
            })
            .ToListAsync(cancellationToken);

        if (groups.Count == 0 && components.Count == 0)
        {
            return null;
        }

        var items = components
            .Where(x => x.GroupId == null)
            .Select(x => new ComboItemDto(x.Id, x.ProductId, x.Name, x.Quantity, x.Unit, x.IsAvailable))
            .ToList();

        var groupDtos = groups
            .Select(group => new ComboGroupDto(
                group.Id,
                group.Name,
                group.MinChoices,
                group.MaxChoices,
                components
                    .Where(x => x.GroupId == group.Id && (!forStaff || x.IsAvailable))
                    .Select(x => new ComboChoiceDto(
                        x.Id, x.ProductId, x.Name, x.Quantity, x.Unit, x.ExtraPrice, x.IsAvailable))
                    .ToList()))
            .ToList();

        decimal baseCost = 0;

        if (!forStaff)
        {
            baseCost = components
                .Where(x => x.GroupId == null)
                .Sum(x => x.UnitCost * x.Quantity);

            foreach (var group in groups)
            {
                baseCost += components
                    .Where(x => x.GroupId == group.Id)
                    .Select(x => x.UnitCost * x.Quantity)
                    .Order()
                    .Take(group.MinChoices)
                    .Sum();
            }

            baseCost = decimal.Round(baseCost, 2, MidpointRounding.AwayFromZero);
        }

        return new ComboDto(items, groupDtos, baseCost);
    }

    /// <summary>
    /// Replaces the combo's contents. The combo must be sold by the piece, and combos cannot hold
    /// other combos. Both lists empty turns it back into an ordinary product.
    /// </summary>
    public static async Task SaveAsync(
        IRestaurantDbContext context,
        ProductEntity combo,
        UpdateComboRequest request,
        CancellationToken cancellationToken)
    {
        var items = request.Items ?? [];
        var groups = request.Groups ?? [];
        var makesCombo = items.Count > 0 || groups.Count > 0;

        if (makesCombo && combo.Unit != SalesUnit.Piece)
        {
            throw Invalid("Unit", "A combo is sold by the piece. Change the product's unit first.");
        }

        if (makesCombo && await context.ComboComponents.AnyAsync(
                x => x.ProductId == combo.Id, cancellationToken))
        {
            throw Invalid("Items", "This product is part of another combo, so it cannot be a combo itself.");
        }

        var productIds = items.Select(x => x.ProductId)
            .Concat(groups.SelectMany(g => g.Choices ?? []).Select(x => x.ProductId))
            .Distinct()
            .ToList();

        var products = await context.Products
            .AsNoTracking()
            .Where(x => productIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Name, x.Unit, x.IsCombo, x.IsActive })
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        foreach (var productId in productIds)
        {
            if (!products.TryGetValue(productId, out var product) || !product.IsActive)
            {
                throw Invalid("Items", "One or more products in the combo do not exist or are not active.");
            }

            if (product.Id == combo.Id || product.IsCombo)
            {
                throw Invalid("Items", $"'{product.Name}' is a combo; a combo cannot hold another combo.");
            }
        }

        var quantities = items.Select(x => (x.ProductId, x.Quantity))
            .Concat(groups.SelectMany(g => g.Choices ?? []).Select(x => (x.ProductId, x.Quantity)));

        foreach (var (productId, quantity) in quantities)
        {
            var product = products[productId];

            if (!SalesUnits.IsValidQuantity(product.Unit, quantity))
            {
                throw Invalid(
                    "Quantity",
                    SalesUnits.IsWhole(product.Unit)
                        ? $"'{product.Name}' is counted in whole numbers."
                        : $"'{product.Name}' allows at most 3 decimals.");
            }
        }

        var oldGroups = await context.ComboGroups
            .Where(x => x.ComboProductId == combo.Id)
            .ToListAsync(cancellationToken);
        var oldComponents = await context.ComboComponents
            .Where(x => x.ComboProductId == combo.Id)
            .ToListAsync(cancellationToken);

        // Rows that stay (the same product, in the same group by name) are updated in place and
        // keep their IDs, so a cashier screen that still shows the old menu can order them until
        // it refreshes. Everything is saved together by the caller.
        var keptGroups = new List<ComboGroupEntity>();
        var keptComponents = new List<ComboComponentEntity>();
        var sort = 0;

        ComboComponentEntity Place(Guid? groupId, Guid productId, decimal quantity, decimal extraPrice)
        {
            var component = oldComponents.FirstOrDefault(x =>
                x.GroupId == groupId && x.ProductId == productId && !keptComponents.Contains(x));

            if (component is null)
            {
                component = new ComboComponentEntity
                {
                    Id = Guid.CreateVersion7(),
                    ComboProductId = combo.Id,
                    GroupId = groupId,
                    ProductId = productId
                };
                context.ComboComponents.Add(component);
            }

            component.Quantity = quantity;
            component.ExtraPrice = extraPrice;
            component.SortOrder = sort++;
            keptComponents.Add(component);
            return component;
        }

        foreach (var item in items)
        {
            Place(null, item.ProductId, item.Quantity, 0);
        }

        var groupSort = 0;

        foreach (var groupRequest in groups)
        {
            var name = groupRequest.Name.Trim();
            var group = oldGroups.FirstOrDefault(x =>
                !keptGroups.Contains(x) &&
                string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));

            if (group is null)
            {
                group = new ComboGroupEntity
                {
                    Id = Guid.CreateVersion7(),
                    ComboProductId = combo.Id
                };
                context.ComboGroups.Add(group);
            }

            group.Name = name;
            group.MinChoices = groupRequest.MinChoices;
            group.MaxChoices = groupRequest.MaxChoices;
            group.SortOrder = groupSort++;
            keptGroups.Add(group);

            foreach (var choice in groupRequest.Choices ?? [])
            {
                Place(group.Id, choice.ProductId, choice.Quantity, choice.ExtraPrice);
            }
        }

        context.ComboComponents.RemoveRange(oldComponents.Where(x => !keptComponents.Contains(x)));
        context.ComboGroups.RemoveRange(oldGroups.Where(x => !keptGroups.Contains(x)));

        combo.IsCombo = makesCombo;
        combo.UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Leaves out combos the till cannot sell right now: a fixed item is off the menu, or a group
    /// has fewer choices on the menu than the customer must pick.
    /// </summary>
    public static IQueryable<ProductEntity> SellableOnly(this IQueryable<ProductEntity> products) =>
        products.Where(p =>
            !p.IsCombo ||
            (!p.ComboComponents.Any(c =>
                 c.GroupId == null &&
                 !(c.ProductEntity.IsActive && c.ProductEntity.CategoryEntity.IsActive)) &&
             !p.ComboGroups.Any(g =>
                 g.Components.Count(c => c.ProductEntity.IsActive && c.ProductEntity.CategoryEntity.IsActive) <
                 g.MinChoices)));

    private static ValidationException Invalid(string property, string message) =>
        new([new ValidationFailure(property, message)]);
}

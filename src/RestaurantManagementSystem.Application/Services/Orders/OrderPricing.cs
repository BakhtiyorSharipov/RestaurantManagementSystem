using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Application.Services.Orders;

/// <summary>
/// Turns requested lines into priced order items from the server's own menu: product price plus
/// selected option prices, with a snapshot of names, costs and options. Used when an order is
/// created and when its lines are changed before payment.
/// </summary>
public static class OrderPricing
{
    public static async Task<List<OrderItemEntity>> BuildItemsAsync(
        IRestaurantDbContext context,
        IReadOnlyList<CreateOrderItemRequest> lines,
        Guid orderId,
        Guid? customerId,
        CancellationToken cancellationToken)
    {
        // A regular customer's own prices replace the menu price (options and upgrades stay).
        var customerPrices = customerId is null
            ? new Dictionary<Guid, decimal>()
            : await context.CustomerPrices
                .AsNoTracking()
                .Where(x => x.CustomerId == customerId)
                .ToDictionaryAsync(x => x.ProductId, x => x.Price, cancellationToken);

        var productIds = lines
            .Select(x => x.ProductId)
            .Distinct()
            .ToList();

        var products = await context.Products
            .AsNoTracking()
            .Include(x => x.Options)
            .Where(x => productIds.Contains(x.Id) && x.IsActive && x.CategoryEntity.IsActive)
            .ToListAsync(cancellationToken);

        if (products.Count != productIds.Count)
        {
            throw new InvalidOperationException(
                "One or more products do not exist or are not on the menu.");
        }

        var productsById = products.ToDictionary(x => x.Id);

        // What each combo on the order holds, with the current menu state of those products.
        var comboIds = products.Where(x => x.IsCombo).Select(x => x.Id).ToList();
        var comboComponents = comboIds.Count == 0
            ? []
            : await context.ComboComponents
                .AsNoTracking()
                .Where(x => comboIds.Contains(x.ComboProductId))
                .OrderBy(x => x.SortOrder)
                .Select(x => new ComboPart(
                    x.Id,
                    x.ComboProductId,
                    x.GroupId,
                    x.Group == null ? null : x.Group.Name,
                    x.ProductId,
                    x.ProductEntity.Name,
                    x.Quantity,
                    x.ProductEntity.Unit,
                    x.ProductEntity.UnitCost,
                    x.ExtraPrice,
                    x.ProductEntity.SendToKitchen,
                    x.ProductEntity.IsActive && x.ProductEntity.CategoryEntity.IsActive))
                .ToListAsync(cancellationToken);
        var comboGroups = comboIds.Count == 0
            ? []
            : await context.ComboGroups
                .AsNoTracking()
                .Where(x => comboIds.Contains(x.ComboProductId))
                .ToListAsync(cancellationToken);
        var items = new List<OrderItemEntity>();

        foreach (var line in lines)
        {
            var product = productsById[line.ProductId];

            var selectedOptionIds = line.Options?
                .Select(x => x.ProductOptionId)
                .ToHashSet() ?? [];

            var selectedOptions = product.Options
                .Where(x => x.IsActive && selectedOptionIds.Contains(x.Id))
                .ToList();

            if (selectedOptions.Count != selectedOptionIds.Count)
            {
                throw new InvalidOperationException(
                    $"One or more selected options are invalid for product '{product.Name}'.");
            }

            if (!SalesUnits.IsValidQuantity(product.Unit, line.Quantity))
            {
                throw new FluentValidation.ValidationException(new[]
                {
                    new FluentValidation.Results.ValidationFailure(
                        "Quantity",
                        SalesUnits.IsWhole(product.Unit)
                            ? $"'{product.Name}' is sold in whole numbers."
                            : $"'{product.Name}' allows at most 3 decimals.")
                });
            }

            var itemId = Guid.NewGuid();
            var basePrice = customerPrices.GetValueOrDefault(product.Id, product.Price);
            var unitPrice = basePrice + selectedOptions.Sum(x => x.AdditionalPrice);
            var unitCost = product.UnitCost;
            var sendToKitchen = product.SendToKitchen;
            var note = line.Note?.Trim();
            List<OrderItemComponentEntity> components = [];

            if (product.IsCombo)
            {
                var picked = PickComboParts(
                    product,
                    line.ComboChoices ?? [],
                    comboComponents.Where(x => x.ComboId == product.Id).ToList(),
                    comboGroups.Where(x => x.ComboProductId == product.Id).ToList());

                unitPrice += picked.Sum(x => x.ExtraPrice);
                // The combo costs what its products cost.
                unitCost = decimal.Round(
                    picked.Sum(x => x.UnitCost * x.Quantity), 2, MidpointRounding.AwayFromZero);
                sendToKitchen = picked.Any(x => x.SendToKitchen);

                var sort = 0;
                components = picked
                    .Select(part => new OrderItemComponentEntity
                    {
                        Id = Guid.NewGuid(),
                        OrderItemId = itemId,
                        ProductId = part.ProductId,
                        ProductName = part.ProductName,
                        GroupName = part.GroupName,
                        Quantity = part.Quantity,
                        Unit = part.Unit,
                        UnitCost = part.UnitCost,
                        ExtraPrice = part.ExtraPrice,
                        SendToKitchen = part.SendToKitchen,
                        SortOrder = sort++
                    })
                    .ToList();
            }
            else if (line.ComboChoices is { Count: > 0 })
            {
                throw new InvalidOperationException(
                    $"'{product.Name}' is not a combo. Refresh the menu.");
            }

            items.Add(new OrderItemEntity
            {
                Id = itemId,
                OrderId = orderId,
                ProductId = product.Id,
                ProductName = product.Name,
                UnitPrice = unitPrice,
                UnitCost = unitCost,
                Quantity = line.Quantity,
                Unit = product.Unit,
                // Money is kept to 2 decimals: 5.5 kg × 12.99 is rounded per line.
                LineTotal = decimal.Round(unitPrice * line.Quantity, 2, MidpointRounding.AwayFromZero),
                SendToKitchen = sendToKitchen,
                IsCombo = product.IsCombo,
                Components = components,
                Note = string.IsNullOrEmpty(note) ? null : note,
                Options = selectedOptions
                    .Select(option => new OrderItemOptionEntity
                    {
                        Id = Guid.NewGuid(),
                        OrderItemId = itemId,
                        OptionName = option.Name,
                        Type = option.Type,
                        AdditionalPrice = option.AdditionalPrice
                    })
                    .ToList()
            });
        }

        return items;
    }

    private sealed record ComboPart(
        Guid Id,
        Guid ComboId,
        Guid? GroupId,
        string? GroupName,
        Guid ProductId,
        string ProductName,
        decimal Quantity,
        Domain.Enums.SalesUnit Unit,
        decimal UnitCost,
        decimal ExtraPrice,
        bool SendToKitchen,
        bool IsAvailable);

    /// <summary>
    /// The fixed items plus the choices the cashier picked, checked against the combo's groups:
    /// between the minimum and maximum per group, only products that are on the menu.
    /// </summary>
    private static List<ComboPart> PickComboParts(
        ProductEntity combo,
        List<Guid> choiceIds,
        List<ComboPart> parts,
        List<ComboGroupEntity> groups)
    {
        var fixedParts = parts.Where(x => x.GroupId == null).ToList();
        var unavailable = fixedParts.FirstOrDefault(x => !x.IsAvailable);

        if (unavailable is not null)
        {
            throw new InvalidOperationException(
                $"'{combo.Name}' cannot be sold now: '{unavailable.ProductName}' is off the menu.");
        }

        var chosenIds = choiceIds.ToHashSet();
        var chosen = parts
            .Where(x => x.GroupId != null && chosenIds.Contains(x.Id))
            .ToList();

        if (chosen.Count != chosenIds.Count || chosen.Any(x => !x.IsAvailable))
        {
            throw new InvalidOperationException(
                $"A choice for '{combo.Name}' is no longer on the menu. Refresh the menu and choose again.");
        }

        foreach (var group in groups)
        {
            var count = chosen.Count(x => x.GroupId == group.Id);

            if (count < group.MinChoices || count > group.MaxChoices)
            {
                throw new FluentValidation.ValidationException(new[]
                {
                    new FluentValidation.Results.ValidationFailure(
                        "ComboChoices",
                        group.MinChoices == group.MaxChoices
                            ? $"'{combo.Name}': choose {group.MinChoices} in '{group.Name}'."
                            : $"'{combo.Name}': choose {group.MinChoices} to {group.MaxChoices} in '{group.Name}'.")
                });
            }
        }

        return fixedParts.Concat(chosen).ToList();
    }
}

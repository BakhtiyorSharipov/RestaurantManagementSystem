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
        CancellationToken cancellationToken)
    {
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
            var unitPrice = product.Price + selectedOptions.Sum(x => x.AdditionalPrice);
            var note = line.Note?.Trim();

            items.Add(new OrderItemEntity
            {
                Id = itemId,
                OrderId = orderId,
                ProductId = product.Id,
                ProductName = product.Name,
                UnitPrice = unitPrice,
                UnitCost = product.UnitCost,
                Quantity = line.Quantity,
                Unit = product.Unit,
                // Money is kept to 2 decimals: 5.5 kg × 12.99 is rounded per line.
                LineTotal = decimal.Round(unitPrice * line.Quantity, 2, MidpointRounding.AwayFromZero),
                SendToKitchen = product.SendToKitchen,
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
}

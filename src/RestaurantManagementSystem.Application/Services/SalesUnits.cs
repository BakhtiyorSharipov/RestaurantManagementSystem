using System.Globalization;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Services;

/// <summary>Rules for quantities in each unit, and the owner's quick amount buttons.</summary>
public static class SalesUnits
{
    public const decimal MaxQuantity = 10_000m;
    public const int MaxQuickAmounts = 6;

    // Counted units: an order can have 2 burgers or 3 boxes, never 2.5.
    public static bool IsWhole(SalesUnit unit) =>
        unit is SalesUnit.Piece or SalesUnit.Portion or SalesUnit.Box;

    /// <summary>Whole numbers for counted units; up to 3 decimals (grams of a kilogram) otherwise.</summary>
    public static bool IsValidQuantity(SalesUnit unit, decimal quantity) =>
        quantity > 0 &&
        quantity <= MaxQuantity &&
        (IsWhole(unit) ? quantity == decimal.Truncate(quantity) : decimal.Round(quantity, 3) == quantity);

    /// <summary>"1, 5, 10, 25" → [1, 5, 10, 25]. Invalid entries make the whole list invalid.</summary>
    public static bool TryParseAmounts(string? value, SalesUnit unit, out List<decimal> amounts)
    {
        amounts = [];

        foreach (var part in (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!decimal.TryParse(part.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ||
                !IsValidQuantity(unit, amount))
            {
                return false;
            }

            amounts.Add(amount);
        }

        amounts = amounts.Distinct().Order().ToList();
        return amounts.Count <= MaxQuickAmounts;
    }

    /// <summary>For reading stored values; anything unreadable is simply left out.</summary>
    public static List<decimal> ParseAmounts(string? value, SalesUnit unit) =>
        TryParseAmounts(value, unit, out var amounts) ? amounts : [];

    public static string? JoinAmounts(IEnumerable<decimal> amounts)
    {
        var list = amounts.Select(x => x.ToString("0.###", CultureInfo.InvariantCulture)).ToList();
        return list.Count == 0 ? null : string.Join(", ", list);
    }
}

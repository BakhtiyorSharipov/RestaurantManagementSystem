namespace RestaurantManagementSystem.Application.Services;

/// <summary>The owner's list of non-cash providers, stored as comma-separated names in Settings.</summary>
public static class PaymentProviders
{
    public const int MaxCount = 10;
    public const int MaxNameLength = 50;

    public static IReadOnlyList<string> Parse(string? value) =>
        (value ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static string? Join(IEnumerable<string>? names)
    {
        var list = (names ?? [])
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return list.Count == 0 ? null : string.Join(", ", list);
    }
}

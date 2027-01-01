using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Seed;

/// <summary>
/// Gives a new restaurant a starting set of expense categories, so the owner can record a bill
/// right away. Runs only while there are no categories at all; the owner can rename, add or
/// deactivate them freely.
/// </summary>
public static class ExpenseCategoryInitializer
{
    // Tajik, the application's default language.
    private static readonly string[] DefaultNames =
    [
        "Маҳсулоти хӯрокворӣ", // Food and ingredients
        "Гӯшт",                // Meat
        "Нон",                 // Bread
        "Нӯшокиҳо",            // Drinks
        "Бастабандӣ",          // Packaging
        "Музди меҳнат",        // Salaries
        "Иҷора",               // Rent
        "Барқ, об, газ",       // Utilities
        "Нақлиёт",             // Transport
        "Таъмир",              // Repairs
        "Дигар"                // Other
    ];

    public static async Task InitializeAsync(
        IRestaurantDbContext dbContext,
        CancellationToken cancellationToken = default)
    {
        if (await dbContext.ExpenseCategories.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;

        foreach (var name in DefaultNames)
        {
            dbContext.ExpenseCategories.Add(new ExpenseCategoryEntity
            {
                Id = Guid.NewGuid(),
                Name = name,
                IsActive = true,
                CreatedAtUtc = now
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

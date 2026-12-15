using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Seed;

public static class RestaurantSettingsInitializer
{
    public static async Task InitializeAsync(
        IRestaurantDbContext dbContext,
        CancellationToken cancellationToken = default)
    {
        var settingsExist = await dbContext.RestaurantSettingsEntities
            .AnyAsync(cancellationToken);

        if (settingsExist)
        {
            return;
        }

        var settings = new RestaurantSettingsEntity
        {
            Id = Guid.NewGuid(),
            RestaurantName = "Restaurant",
            PrimaryColor = "#171717",
            AccentColor = "#FACC15",
            BackgroundColor = "#FFFFFF",
            IsClockEnabled = true,
            IsWeatherEnabled = false,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        dbContext.RestaurantSettingsEntities.Add(settings);

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
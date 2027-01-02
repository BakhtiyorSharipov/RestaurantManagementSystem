using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Interfaces.Files;
using RestaurantManagementSystem.Application.Responses.Settings;

namespace RestaurantManagementSystem.Application.CQRS.Settings.Commands.UpdateRestaurantSettings;

public class UpdateRestaurantSettingsCommandHandler(
    IRestaurantDbContext dbContext,
    IRestaurantImageStorage imageStorage )
    : IRequestHandler<UpdateRestaurantSettingsCommand, RestaurantSettingsDto>
{
    public async Task<RestaurantSettingsDto> Handle(
        UpdateRestaurantSettingsCommand command,
        CancellationToken cancellationToken)
    {
        var settings = await dbContext.RestaurantSettingsEntities
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
        {
            throw new InvalidOperationException(
                "Restaurant settings have not been initialized.");
        }

        var request = command.Request;
        var oldLogoUrl = settings.LogoUrl;
        string? newLogoUrl = null;

        if (request.Image is not null)
        {
            newLogoUrl = await imageStorage.SaveAsync(
                request.Image,
                cancellationToken);
        }

        settings.RestaurantName = request.RestaurantName.Trim();
        settings.PhoneNumber = request.PhoneNumber?.Trim();
        settings.Address = request.Address?.Trim();
        settings.PrimaryColor = request.PrimaryColor;
        settings.AccentColor = request.AccentColor;
        settings.IsClockEnabled = request.IsClockEnabled;
        settings.IsWeatherEnabled = request.IsWeatherEnabled;
        settings.WeatherLocation = request.WeatherLocation?.Trim();
        settings.NonCashProviders = Services.PaymentProviders.Join(
            Services.PaymentProviders.Parse(request.NonCashProviders));
        settings.PayLaterEnabled = request.PayLaterEnabled ?? settings.PayLaterEnabled;
        settings.SeparateCustomerSales = request.SeparateCustomerSales ?? settings.SeparateCustomerSales;

        if (newLogoUrl is not null)
        {
            settings.LogoUrl = newLogoUrl;
        }

        settings.UpdatedAtUtc = DateTimeOffset.UtcNow;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            if (newLogoUrl is not null)
            {
                await imageStorage.DeleteAsync(newLogoUrl, cancellationToken);
            }

            throw;
        }

        if (newLogoUrl is not null && oldLogoUrl is not null)
        {
            await imageStorage.DeleteAsync(oldLogoUrl, cancellationToken);
        }

        return new RestaurantSettingsDto(
            settings.Id,
            settings.RestaurantName,
            settings.LogoUrl,
            settings.PhoneNumber,
            settings.Address,
            settings.PrimaryColor,
            settings.AccentColor,
            settings.IsClockEnabled,
            settings.IsWeatherEnabled,
            settings.WeatherLocation,
            settings.CreatedAtUtc,
            settings.UpdatedAtUtc,
            Services.PaymentProviders.Parse(settings.NonCashProviders),
            settings.PayLaterEnabled,
            settings.SeparateCustomerSales
        );
    }
}
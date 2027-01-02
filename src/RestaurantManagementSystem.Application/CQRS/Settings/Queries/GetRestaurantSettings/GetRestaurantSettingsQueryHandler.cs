using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Settings;

namespace RestaurantManagementSystem.Application.CQRS.Settings.Queries.GetRestaurantSettings;

public class GetRestaurantSettingsQueryHandler(
    IRestaurantDbContext dbContext)
    : IRequestHandler<GetRestaurantSettingsQuery, RestaurantSettingsDto>
{
    public async Task<RestaurantSettingsDto> Handle(
        GetRestaurantSettingsQuery request,
        CancellationToken cancellationToken)
    {
        var settings = await dbContext.RestaurantSettingsEntities
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
        {
            throw new InvalidOperationException(
                "Restaurant settings have not been initialized.");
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
using MediatR;
using RestaurantManagementSystem.Application.Requests.Settings;
using RestaurantManagementSystem.Application.Responses.Settings;

namespace RestaurantManagementSystem.Application.CQRS.Settings.Commands.UpdateRestaurantSettings;

public record UpdateRestaurantSettingsCommand(
    UpdateRestaurantSettingsRequest Request)
    : IRequest<RestaurantSettingsDto>;
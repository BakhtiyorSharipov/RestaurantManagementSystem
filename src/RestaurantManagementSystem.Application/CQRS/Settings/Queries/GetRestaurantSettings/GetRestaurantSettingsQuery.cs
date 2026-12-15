using MediatR;
using RestaurantManagementSystem.Application.Responses.Settings;

namespace RestaurantManagementSystem.Application.CQRS.Settings.Queries.GetRestaurantSettings;

public record GetRestaurantSettingsQuery : IRequest<RestaurantSettingsDto>;
using MediatR;
using RestaurantManagementSystem.Application.Responses.Authentication;

namespace RestaurantManagementSystem.Application.CQRS.Authentication.Commands.RefreshSession;

/// <summary>"Stay signed in": a fresh token for the signed-in employee, before the current one ends.</summary>
public record RefreshSessionCommand : IRequest<LoginResponse>;

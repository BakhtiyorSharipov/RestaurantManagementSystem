using MediatR;
using RestaurantManagementSystem.Application.Responses.Authentication;

namespace RestaurantManagementSystem.Application.CQRS.Authentication.Commands.Login;

public record LoginCommand(
    string Username,
    string Password) : IRequest<LoginResponse>;
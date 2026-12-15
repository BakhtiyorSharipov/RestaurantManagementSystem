using MediatR;

namespace RestaurantManagementSystem.Application.CQRS.Authentication.Commands.ChangePassword;

public record ChangePasswordCommand(
    string CurrentPassword,
    string NewPassword,
    string ConfirmNewPassword) : IRequest<Unit>;
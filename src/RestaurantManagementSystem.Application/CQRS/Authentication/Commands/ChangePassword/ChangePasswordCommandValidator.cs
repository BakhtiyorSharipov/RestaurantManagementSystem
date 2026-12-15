using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Authentication.Commands.ChangePassword;

public class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordCommandValidator()
    {
        RuleFor(command => command.CurrentPassword)
            .NotEmpty()
            .WithMessage("Current password is required.");

        RuleFor(command => command.NewPassword)
            .NotEmpty()
            .WithMessage("New password is required.")
            .MinimumLength(8)
            .WithMessage("Password must contain at least 8 characters.");

        RuleFor(command => command.ConfirmNewPassword)
            .Equal(command => command.NewPassword)
            .WithMessage("Password confirmation does not match.");

        RuleFor(command => command)
            .Must(command => command.CurrentPassword != command.NewPassword)
            .WithMessage("New password must be different from current password.");
    }
}
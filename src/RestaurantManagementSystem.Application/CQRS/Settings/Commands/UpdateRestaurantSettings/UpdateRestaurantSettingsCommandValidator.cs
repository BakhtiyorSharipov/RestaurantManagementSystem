using FluentValidation;

namespace RestaurantManagementSystem.Application.CQRS.Settings.Commands.UpdateRestaurantSettings;

public class UpdateRestaurantSettingsCommandValidator
    : AbstractValidator<UpdateRestaurantSettingsCommand>
{
    public UpdateRestaurantSettingsCommandValidator()
    {
        RuleFor(x => x.Request)
            .NotNull();

        RuleFor(x => x.Request.RestaurantName)
            .NotEmpty()
            .MaximumLength(150);

        RuleFor(x => x.Request.PhoneNumber)
            .MaximumLength(30);

        RuleFor(x => x.Request.Address)
            .MaximumLength(300);

        RuleFor(x => x.Request.PrimaryColor)
            .NotEmpty()
            .Matches("^#[0-9A-Fa-f]{6}$");

        RuleFor(x => x.Request.AccentColor)
            .NotEmpty()
            .Matches("^#[0-9A-Fa-f]{6}$");

        RuleFor(x => x.Request.WeatherLocation)
            .MaximumLength(150)
            .NotEmpty()
            .When(x => x.Request.IsWeatherEnabled);
    }
}
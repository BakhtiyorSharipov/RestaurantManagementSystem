using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using RestaurantManagementSystem.Application.Behaviors;

namespace RestaurantManagementSystem.Application;

public static class ServiceCollection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services)
    {
        services.AddMediatR(configuration =>
        {
            configuration.RegisterServicesFromAssembly(
                typeof(ServiceCollection).Assembly);

            configuration.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(
            typeof(ServiceCollection).Assembly);

        return services;
    }
}
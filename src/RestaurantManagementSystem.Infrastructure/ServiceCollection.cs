using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Interfaces.Files;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Infrastructure.Authentication;
using RestaurantManagementSystem.Infrastructure.Persistence;
using RestaurantManagementSystem.Infrastructure.Persistence.Seed;
using RestaurantManagementSystem.Infrastructure.Services;

namespace RestaurantManagementSystem.Infrastructure;

public static class ServiceCollection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<RestaurantDbContext>(options =>
        {
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection"));
        });

        services.AddScoped<IRestaurantDbContext>(serviceProvider =>
        {
            return serviceProvider.GetRequiredService<RestaurantDbContext>();
        });

        services.Configure<JwtSettings>(
            configuration.GetSection(JwtSettings.SectionName));
        services.Configure<InitialAdminSettings>(
            configuration.GetSection(InitialAdminSettings.SectionName));
        
        services.AddScoped<InitialAdminSeeder>();
        services.AddScoped<IPasswordHasher<EmployeeEntity>, PasswordHasher<EmployeeEntity>>();
        services.AddScoped<IPasswordService, PasswordService>();
        services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddMemoryCache();
        services.AddSingleton<ILoginAttemptTracker, LoginAttemptTracker>();
        services.AddScoped<IProductImageStorage, ProductImageStorage>();
        services.AddScoped<IRestaurantImageStorage, RestaurantImageStorage>();
        return services;
    }
}
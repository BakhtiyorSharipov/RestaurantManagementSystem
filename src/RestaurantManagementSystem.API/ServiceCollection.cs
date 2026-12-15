using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using RestaurantManagementSystem.API.Authentication;
using RestaurantManagementSystem.API.Hubs;
using RestaurantManagementSystem.API.Infrastructure.Swagger;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Interfaces.Notifications;
using RestaurantManagementSystem.Infrastructure.Authentication;

namespace RestaurantManagementSystem.API;

public static class ServiceCollection
{
    public static IServiceCollection AddApiServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        JwtSettings jwtSettings = configuration
                                      .GetSection(JwtSettings.SectionName)
                                      .Get<JwtSettings>()
                                  ?? throw new InvalidOperationException(
                                      "JWT settings are not configured.");

        if (string.IsNullOrWhiteSpace(jwtSettings.SecretKey))
        {
            throw new InvalidOperationException(
                "JWT SecretKey is not configured.");
        }

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings.Issuer,

                    ValidateAudience = true,
                    ValidAudience = jwtSettings.Audience,

                    ValidateLifetime = true,

                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtSettings.SecretKey)),

                    ClockSkew = TimeSpan.Zero
                };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];

                        var path = context.HttpContext.Request.Path;

                        if (!string.IsNullOrEmpty(accessToken) &&
                            path.StartsWithSegments("/hubs/restaurant"))
                        {
                            context.Token = accessToken;
                        }

                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async context =>
                    {
                        ClaimsPrincipal? principal = context.Principal;

                        string? employeeIdClaim = principal?.FindFirstValue(
                            ClaimTypes.NameIdentifier);

                        string? tokenVersionClaim = principal?.FindFirstValue(
                            "token_version");

                        if (!Guid.TryParse(employeeIdClaim, out Guid employeeId) ||
                            !int.TryParse(tokenVersionClaim, out int tokenVersion))
                        {
                            context.Fail("Invalid token.");
                            return;
                        }

                        IRestaurantDbContext dbContext = context.HttpContext
                            .RequestServices
                            .GetRequiredService<IRestaurantDbContext>();

                        bool isValid = await dbContext.Employees
                            .AsNoTracking()
                            .AnyAsync(employee =>
                                    employee.Id == employeeId &&
                                    employee.IsActive &&
                                    employee.TokenVersion == tokenVersion,
                                context.HttpContext.RequestAborted);

                        if (!isValid)
                        {
                            context.Fail("Invalid or revoked token.");
                        }
                    }
                };
            });

        services.AddAuthorization();
        services.AddHttpContextAccessor();
        services.AddSwagger();
        services.AddCors(options =>
        {
            options.AddPolicy("Frontend", policy =>
            {
                policy
                    .WithOrigins("http://localhost:5173")
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });

        services.AddScoped<IUserDataProvider, UserDataProvider>();
        services.AddScoped<IOrderNotificationService, OrderNotificationService>();
        return services;
        
    }
}
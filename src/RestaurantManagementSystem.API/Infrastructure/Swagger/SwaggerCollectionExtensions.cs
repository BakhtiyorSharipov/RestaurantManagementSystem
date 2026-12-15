using Asp.Versioning.ApiExplorer;
using Microsoft.OpenApi;

namespace RestaurantManagementSystem.API.Infrastructure.Swagger;

public static class SwaggerCollectionExtensions
{
    public static IServiceCollection AddSwagger(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();

        services.AddSwaggerGen(options =>
        {
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Description = "Enter your JWT access token.",
                Name = "Authorization",
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            });

            options.OperationFilter<AuthorizeCheckOperationFilter>();
        });

        services.ConfigureOptions<ConfigureSwaggerOptions>();

        return services;
    }

    public static IApplicationBuilder AddSwaggerUI(this IApplicationBuilder app)
    {
        var provider = app.ApplicationServices
            .GetRequiredService<IApiVersionDescriptionProvider>();

        app.UseSwagger();

        app.UseSwaggerUI(options =>
        {
            foreach (var description in provider.ApiVersionDescriptions)
            {
                options.SwaggerEndpoint(
                    $"/swagger/{description.GroupName}/swagger.json",
                    $"Restaurant Management System API {description.GroupName.ToUpperInvariant()}");
            }

            options.DocumentTitle = "Restaurant Management System API";
        });

        return app;
    }
}
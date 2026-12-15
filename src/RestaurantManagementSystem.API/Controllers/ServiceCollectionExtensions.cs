using Asp.Versioning;

namespace RestaurantManagementSystem.API.Controllers;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddControllerVersioning(this IServiceCollection services)
    {
        var apiVersioningBuilder = services
            .AddApiVersioning(
                options =>
                {
                    options.DefaultApiVersion = new ApiVersion(1, 0);
                    options.ApiVersionReader = new UrlSegmentApiVersionReader();
                    options.ReportApiVersions = true;
                })
            .AddMvc();

        apiVersioningBuilder.AddApiExplorer(
            options =>
            {
                options.GroupNameFormat = "'v'VVV";
                options.SubstituteApiVersionInUrl = true;
            });

        return services;
    }
}
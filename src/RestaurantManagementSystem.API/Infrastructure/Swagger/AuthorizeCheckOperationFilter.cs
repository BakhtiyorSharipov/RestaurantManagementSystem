using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace RestaurantManagementSystem.API.Infrastructure.Swagger;

public class AuthorizeCheckOperationFilter : IOperationFilter
{
    public void Apply(
        OpenApiOperation operation,
        OperationFilterContext context)
    {
        bool hasAuthorize = context.MethodInfo
                                .GetCustomAttributes(true)
                                .OfType<AuthorizeAttribute>()
                                .Any()
                            ||
                            context.MethodInfo.DeclaringType?
                                .GetCustomAttributes(true)
                                .OfType<AuthorizeAttribute>()
                                .Any() == true;

        bool allowsAnonymous = context.MethodInfo
                                   .GetCustomAttributes(true)
                                   .OfType<AllowAnonymousAttribute>()
                                   .Any()
                               ||
                               context.MethodInfo.DeclaringType?
                                   .GetCustomAttributes(true)
                                   .OfType<AllowAnonymousAttribute>()
                                   .Any() == true;

        if (!hasAuthorize || allowsAnonymous)
        {
            return;
        }

        operation.Security ??= new List<OpenApiSecurityRequirement>();

        operation.Security ??= [];

        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
        });
    }
}
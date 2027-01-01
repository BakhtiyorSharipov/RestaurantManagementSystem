using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using RestaurantManagementSystem.API;
using RestaurantManagementSystem.API.Controllers;
using RestaurantManagementSystem.API.Hubs;
using RestaurantManagementSystem.API.Infrastructure.Swagger;
using RestaurantManagementSystem.API.Middlewares;
using RestaurantManagementSystem.Application;
using RestaurantManagementSystem.Infrastructure;
using RestaurantManagementSystem.Infrastructure.Persistence;
using RestaurantManagementSystem.Infrastructure.Persistence.Seed;

// One-shot commands run by Setup and Manager. Both read the owner password from stdin and exit.
var setupOwner = args is ["--seed-owner"];
var resetOwner = args is ["--reset-owner"];
var builder = WebApplication.CreateBuilder(setupOwner || resetOwner ? Array.Empty<string>() : args);
if (setupOwner || resetOwner)
{
    var password = await Console.In.ReadLineAsync();
    if (password is null || !System.Text.RegularExpressions.Regex.IsMatch(password, @"\A[A-Za-z0-9._!@%+-]{14,64}\z"))
        throw new InvalidOperationException("Owner password is missing or invalid.");
    builder.Configuration["InitialAdmin:Username"] = "admin";
    builder.Configuration["InitialAdmin:Password"] = password;
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor |
        ForwardedHeaders.XForwardedProto;

    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddControllers();
builder.Services.AddLoginRateLimit();

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApiServices(builder.Configuration);
builder.Services.AddApplication();
builder.Services.AddControllerVersioning();
builder.Services.AddSignalR();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<RestaurantDbContext>(name: "database");

var app = builder.Build();

app.UseForwardedHeaders();

app.UseExceptionHandling();

if (app.Environment.IsDevelopment())
{
    app.AddSwaggerUI();
}

using (IServiceScope scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider
        .GetRequiredService<RestaurantDbContext>();

    if (app.Environment.IsDevelopment())
    {
        await dbContext.Database.MigrateAsync();
    }

    var seeder = scope.ServiceProvider
        .GetRequiredService<InitialAdminSeeder>();

    if (resetOwner)
    {
        await seeder.ResetOwnerAsync();
        return;
    }

    await seeder.SeedAsync(requireEmpty: setupOwner);
    if (setupOwner) return;

    await RestaurantSettingsInitializer.InitializeAsync(dbContext);
    await ExpenseCategoryInitializer.InitializeAsync(dbContext);
}

app.UseHttpsRedirection();

app.UseCors("Frontend");

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

var webRootPath = app.Environment.WebRootPath
                  ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");

var restaurantImagesPath = Path.Combine(
    webRootPath,
    "uploads",
    "restaurant");

Directory.CreateDirectory(restaurantImagesPath);

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(webRootPath)
});

app.MapControllers();
app.MapHub<RestaurantHub>("/hubs/restaurant");

app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
});

app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = check => check.Name == "database"
});
app.Run();

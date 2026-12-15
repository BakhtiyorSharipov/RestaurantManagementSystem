using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using RestaurantManagementSystem.API;
using RestaurantManagementSystem.API.Controllers;
using RestaurantManagementSystem.API.Hubs;
using RestaurantManagementSystem.API.Infrastructure.Swagger;
using RestaurantManagementSystem.API.Middlewares;
using RestaurantManagementSystem.Application;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Infrastructure;
using RestaurantManagementSystem.Infrastructure.Persistence;
using RestaurantManagementSystem.Infrastructure.Persistence.Seed;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApiServices(builder.Configuration);
builder.Services.AddApplication();
builder.Services.AddControllerVersioning();
builder.Services.AddSignalR();

var app = builder.Build();

app.UseExceptionHandling();
if (app.Environment.IsDevelopment())
{
    app.AddSwaggerUI();
}
using (IServiceScope scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider
        .GetRequiredService<RestaurantDbContext>();

    await dbContext.Database.MigrateAsync();

    var seeder = scope.ServiceProvider
        .GetRequiredService<InitialAdminSeeder>();

    await seeder.SeedAsync();

    await RestaurantSettingsInitializer.InitializeAsync(dbContext);
}

app.UseHttpsRedirection();
app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();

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

app.Run();
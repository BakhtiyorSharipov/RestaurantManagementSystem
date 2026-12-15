using Microsoft.AspNetCore.Hosting;
using RestaurantManagementSystem.Application.Interfaces.Files;

namespace RestaurantManagementSystem.Infrastructure.Services;

public class RestaurantImageStorage(
    IWebHostEnvironment environment)
    : ImageStorage(environment, "uploads/restaurant"),
        IRestaurantImageStorage;
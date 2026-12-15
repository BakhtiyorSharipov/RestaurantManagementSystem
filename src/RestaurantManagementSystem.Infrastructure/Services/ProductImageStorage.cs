using Microsoft.AspNetCore.Hosting;
using RestaurantManagementSystem.Application.Interfaces.Files;

namespace RestaurantManagementSystem.Infrastructure.Services;

public class ProductImageStorage(
    IWebHostEnvironment environment)
    : ImageStorage(environment, "uploads/products"),
        IProductImageStorage;
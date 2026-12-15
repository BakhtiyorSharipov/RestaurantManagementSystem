using Microsoft.AspNetCore.Http;

namespace RestaurantManagementSystem.Application.Interfaces.Files;

public interface IImageStorage
{
    Task<string> SaveAsync(
        IFormFile image,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        string? imageUrl,
        CancellationToken cancellationToken);
}
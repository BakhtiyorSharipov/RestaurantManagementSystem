using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using RestaurantManagementSystem.Application.Interfaces.Files;

namespace RestaurantManagementSystem.Infrastructure.Services;

public class ImageStorage(
    IWebHostEnvironment environment,
    string uploadFolder) : IImageStorage
{
    private const long MaxFileSize = 5 * 1024 * 1024;
    private readonly string _uploadFolder = uploadFolder;

    private static readonly Dictionary<string, string[]> AllowedMimeTypes = new()
    {
        ["image/jpeg"] = [".jpg", ".jpeg"],
        ["image/png"] = [".png"],
        ["image/webp"] = [".webp"]
    };

    private static readonly HashSet<string> AllowedExtensions =
        [".jpg", ".jpeg", ".png", ".webp"];

    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private string UploadPath
    {
        get
        {
            var webRoot = environment.WebRootPath
                          ?? Path.Combine(environment.ContentRootPath, "wwwroot");

            return Path.Combine(webRoot, _uploadFolder);
        }
    }

    // Upload problems are the user's to fix, so they are returned as 400 validation errors.
    private static FluentValidation.ValidationException Invalid(string message) =>
        new(new[] { new FluentValidation.Results.ValidationFailure("Image", message) });

    public async Task<string> SaveAsync(
        IFormFile image,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);

        if (image.Length == 0)
            throw Invalid("Image cannot be empty.");

        if (image.Length > MaxFileSize)
            throw Invalid("Image size cannot exceed 5 MB.");

        var contentType = image.ContentType
            .Split(';')[0]
            .Trim()
            .ToLowerInvariant();

        if (!AllowedMimeTypes.TryGetValue(contentType, out var extensionsForMime))
            throw Invalid("Only JPEG, PNG, and WebP images are allowed.");

        var extension = Path.GetExtension(image.FileName).ToLowerInvariant();

        if (!extensionsForMime.Contains(extension))
            throw Invalid("Image file extension does not match its content type.");

        var detectedExtension = await DetectImageExtensionAsync(image, cancellationToken);

        if (detectedExtension is null)
            throw Invalid("The uploaded file is not a valid JPEG, PNG, or WebP image.");

        // Save with the extension of the real content, so a renamed file still gets a correct name.
        var saveExtension = detectedExtension;

        Directory.CreateDirectory(UploadPath);

        var fileName = $"{Guid.NewGuid():N}{saveExtension}";
        var filePath = Path.Combine(UploadPath, fileName);

        try
        {
            await using var stream = new FileStream(
                filePath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous);

            await image.CopyToAsync(stream, cancellationToken);
        }
        catch
        {
            if (File.Exists(filePath))
                File.Delete(filePath);

            throw;
        }

        return $"/{_uploadFolder}/{fileName}";
    }

    private static async Task<string?> DetectImageExtensionAsync(
        IFormFile image,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[12];
        await using var stream = image.OpenReadStream();

        var totalRead = 0;
        while (totalRead < buffer.Length)
        {
            var read = await stream.ReadAsync(
                buffer.AsMemory(totalRead, buffer.Length - totalRead),
                cancellationToken);

            if (read == 0)
                break;

            totalRead += read;
        }

        var header = buffer.AsSpan(0, totalRead);

        if (header.Length >= JpegSignature.Length &&
            header[..JpegSignature.Length].SequenceEqual(JpegSignature))
        {
            return ".jpg";
        }

        if (header.Length >= PngSignature.Length &&
            header[..PngSignature.Length].SequenceEqual(PngSignature))
        {
            return ".png";
        }

        if (header.Length >= 12 &&
            header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
            header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50)
        {
            return ".webp";
        }

        return null;
    }

    public Task DeleteAsync(
        string? imageUrl,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(imageUrl))
            return Task.CompletedTask;

        var expectedPrefix = $"/{_uploadFolder}/";

        if (!imageUrl.StartsWith(expectedPrefix, StringComparison.Ordinal))
            return Task.CompletedTask;

        var fileName = imageUrl[expectedPrefix.Length..];

        if (fileName.Contains('/') ||
            fileName.Contains('\\') ||
            fileName.Contains(".."))
        {
            return Task.CompletedTask;
        }

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var nameWithoutExtension = Path.GetFileNameWithoutExtension(fileName);

        if (!AllowedExtensions.Contains(extension) ||
            !Guid.TryParseExact(nameWithoutExtension, "N", out _))
        {
            return Task.CompletedTask;
        }

        var filePath = Path.Combine(UploadPath, fileName);

        if (File.Exists(filePath))
            File.Delete(filePath);

        return Task.CompletedTask;
    }
}
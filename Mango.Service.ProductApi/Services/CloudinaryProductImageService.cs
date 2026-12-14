using CloudinaryDotNet;
using CloudinaryDotNet.Actions;

namespace Mango.Service.ProductApi.Services;

public sealed class CloudinaryProductImageService : IProductImageService
{
    private const long MaxFileSizeBytes = 10 * 1024 * 1024; // Cloudinary free plan 10 MB image limit
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif"
    };

    private readonly Cloudinary? _cloudinary;
    private readonly string _folder;
    private readonly ILogger<CloudinaryProductImageService> _logger;

    public CloudinaryProductImageService(IConfiguration configuration, ILogger<CloudinaryProductImageService> logger)
    {
        _logger = logger;
        _folder = configuration["Cloudinary:Folder"] ?? "mango/products";

        var cloudinaryUrl = configuration["Cloudinary:Url"] ?? configuration["CLOUDINARY_URL"];
        if (!string.IsNullOrWhiteSpace(cloudinaryUrl))
        {
            _cloudinary = new Cloudinary(cloudinaryUrl) { Api = { Secure = true } };
            return;
        }

        var cloudName = configuration["Cloudinary:CloudName"];
        var apiKey = configuration["Cloudinary:ApiKey"];
        var apiSecret = configuration["Cloudinary:ApiSecret"];

        if (!string.IsNullOrWhiteSpace(cloudName) &&
            !string.IsNullOrWhiteSpace(apiKey) &&
            !string.IsNullOrWhiteSpace(apiSecret))
        {
            var account = new Account(cloudName, apiKey, apiSecret);
            _cloudinary = new Cloudinary(account) { Api = { Secure = true } };
        }
    }

    public bool IsConfigured => _cloudinary is not null;

    public async Task<UploadedProductImage> UploadAsync(
        IFormFile file,
        int productId,
        CancellationToken cancellationToken = default)
    {
        if (_cloudinary is null)
        {
            throw new InvalidOperationException(
                "Cloudinary is not configured. Set Cloudinary__CloudName, Cloudinary__ApiKey, and Cloudinary__ApiSecret (or CLOUDINARY_URL).");
        }

        if (file.Length <= 0)
        {
            throw new InvalidOperationException("Uploaded image file is empty.");
        }

        if (file.Length > MaxFileSizeBytes)
        {
            throw new InvalidOperationException("Image file exceeds the 10 MB upload limit.");
        }

        var extension = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
        {
            throw new InvalidOperationException("Unsupported image format. Allowed formats: .jpg, .jpeg, .png, .webp, .gif.");
        }

        await using var stream = file.OpenReadStream();
        var uploadParams = new ImageUploadParams
        {
            File = new FileDescription(file.FileName, stream),
            Folder = _folder,
            PublicId = $"product-{productId}-{Guid.NewGuid():N}",
            Overwrite = true,
            UniqueFilename = false,
            UseFilename = false
        };

        var result = await _cloudinary.UploadAsync(uploadParams, cancellationToken);
        if (result.Error is not null || result.SecureUrl is null)
        {
            throw new InvalidOperationException(
                $"Cloudinary upload failed: {result.Error?.Message ?? "No secure URL returned."}");
        }

        return new UploadedProductImage(result.SecureUrl.ToString(), result.PublicId);
    }

    public async Task<UploadedProductImage?> UploadFromUrlAsync(
        string imageUrl,
        string publicId,
        CancellationToken cancellationToken = default)
    {
        if (_cloudinary is null || string.IsNullOrWhiteSpace(imageUrl))
        {
            return null;
        }

        try
        {
            var uploadParams = new ImageUploadParams
            {
                File = new FileDescription(imageUrl),
                Folder = _folder,
                PublicId = publicId,
                Overwrite = true,
                UniqueFilename = false,
                UseFilename = false
            };

            var result = await _cloudinary.UploadAsync(uploadParams, cancellationToken);
            if (result.Error is not null || result.SecureUrl is null)
            {
                _logger.LogWarning(
                    "Cloudinary URL upload failed for {PublicId}: {Error}",
                    publicId,
                    result.Error?.Message ?? "No secure URL returned.");
                return null;
            }

            return new UploadedProductImage(result.SecureUrl.ToString(), result.PublicId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unexpected error uploading remote image {PublicId} to Cloudinary", publicId);
            return null;
        }
    }

    public async Task DeleteAsync(string? publicId, CancellationToken cancellationToken = default)
    {
        if (_cloudinary is null || string.IsNullOrWhiteSpace(publicId))
        {
            return;
        }

        // Skip legacy local file paths that were never stored in Cloudinary
        if (publicId.StartsWith("wwwroot", StringComparison.OrdinalIgnoreCase) ||
            publicId.Contains('\\'))
        {
            return;
        }

        try
        {
            var result = await _cloudinary.DestroyAsync(new DeletionParams(publicId));
            if (result.Error is not null)
            {
                _logger.LogWarning(
                    "Cloudinary failed to delete image {PublicId}: {Error}",
                    publicId,
                    result.Error.Message);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unexpected error deleting Cloudinary image {PublicId}", publicId);
        }
    }
}


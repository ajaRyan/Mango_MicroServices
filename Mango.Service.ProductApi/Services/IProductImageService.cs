namespace Mango.Service.ProductApi.Services;

public sealed record UploadedProductImage(string SecureUrl, string PublicId);

public interface IProductImageService
{
    bool IsConfigured { get; }
    Task<UploadedProductImage> UploadAsync(IFormFile file, int productId, CancellationToken cancellationToken = default);
    Task<UploadedProductImage?> UploadFromUrlAsync(string imageUrl, string publicId, CancellationToken cancellationToken = default);
    Task DeleteAsync(string? publicId, CancellationToken cancellationToken = default);
}


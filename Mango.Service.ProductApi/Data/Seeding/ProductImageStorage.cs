using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Mango.Service.ProductApi.Services;

namespace Mango.Service.ProductApi.Data.Seeding;

public sealed record StoredProductImage(string ImageLocalPath, string ImageUrl);

/// <summary>
/// Uploads seeded product images to Cloudinary when configured, or falls back to remote HTTPS URLs.
/// </summary>
public sealed partial class ProductImageStorage
{
    private readonly IProductImageService _imageService;

    public ProductImageStorage(IProductImageService imageService)
    {
        _imageService = imageService;
    }

    public async Task<StoredProductImage?> DownloadAndSaveAsync(
        string productTitle,
        string? thumbnailUrl,
        IReadOnlyList<string>? imageUrls,
        CancellationToken cancellationToken = default)
    {
        var candidateUrls = BuildCandidateUrls(thumbnailUrl, imageUrls);
        if (candidateUrls.Count == 0)
        {
            return null;
        }

        foreach (var url in candidateUrls)
        {
            if (_imageService.IsConfigured)
            {
                var publicId = BuildDeterministicPublicId(productTitle, url);
                var uploaded = await _imageService.UploadFromUrlAsync(url, publicId, cancellationToken);
                if (uploaded is not null)
                {
                    return new StoredProductImage(uploaded.PublicId, uploaded.SecureUrl);
                }
            }
            else if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            {
                return new StoredProductImage(string.Empty, url);
            }
        }

        return null;
    }

    private static List<string> BuildCandidateUrls(string? thumbnailUrl, IReadOnlyList<string>? imageUrls)
    {
        var urls = new List<string>();
        if (!string.IsNullOrWhiteSpace(thumbnailUrl))
        {
            urls.Add(thumbnailUrl.Trim());
        }

        if (imageUrls != null)
        {
            foreach (var img in imageUrls)
            {
                if (!string.IsNullOrWhiteSpace(img) && !urls.Contains(img.Trim(), StringComparer.OrdinalIgnoreCase))
                {
                    urls.Add(img.Trim());
                }
            }
        }

        return urls;
    }

    private static string BuildDeterministicPublicId(string title, string url)
    {
        var slug = NonAlphanumericRegex().Replace(title.ToLowerInvariant(), "-").Trim('-');
        if (slug.Length > 40)
        {
            slug = slug[..40].TrimEnd('-');
        }
        if (string.IsNullOrEmpty(slug))
        {
            slug = "product";
        }

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(url));
        var shortHash = Convert.ToHexString(hashBytes)[..8].ToLowerInvariant();
        return $"dummy-{slug}-{shortHash}";
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumericRegex();
}


using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Mango.Service.ProductApi.Data.Seeding;

public sealed record StoredProductImage(string ImageLocalPath, string ImageUrl);

/// <summary>
/// Downloads product images to wwwroot/ProductImages and builds local paths and public URLs.
/// </summary>
public sealed partial class ProductImageStorage
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif"
    };

    private readonly HttpClient _httpClient;
    private readonly string _contentRootPath;
    private readonly string _publicBaseUrl;

    public ProductImageStorage(HttpClient httpClient, string contentRootPath, string publicBaseUrl)
    {
        _httpClient = httpClient;
        _contentRootPath = contentRootPath;
        _publicBaseUrl = publicBaseUrl.TrimEnd('/');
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

        var imagesDir = Path.Combine(_contentRootPath, "wwwroot", "ProductImages");
        Directory.CreateDirectory(imagesDir);

        foreach (var url in candidateUrls)
        {
            var ext = ResolveExtension(url);
            var fileName = BuildDeterministicFileName(productTitle, url, ext);
            var relativePath = Path.Combine("wwwroot", "ProductImages", fileName);
            var fullPath = Path.Combine(_contentRootPath, relativePath);

            if (!File.Exists(fullPath))
            {
                try
                {
                    using var response = await _httpClient.GetAsync(url, cancellationToken);
                    if (!response.IsSuccessStatusCode)
                    {
                        continue;
                    }

                    var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
                    if (bytes.Length == 0)
                    {
                        continue;
                    }

                    await File.WriteAllBytesAsync(fullPath, bytes, cancellationToken);
                }
                catch (HttpRequestException)
                {
                    continue;
                }
            }

            var imageUrl = $"{_publicBaseUrl}/ProductImages/{fileName}";
            return new StoredProductImage(relativePath, imageUrl);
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

    private static string ResolveExtension(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            var ext = Path.GetExtension(uri.AbsolutePath);
            if (!string.IsNullOrWhiteSpace(ext) && AllowedExtensions.Contains(ext))
            {
                return ext.ToLowerInvariant();
            }
        }

        return ".webp";
    }

    private static string BuildDeterministicFileName(string title, string url, string extension)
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
        return $"dummy-{slug}-{shortHash}{extension}";
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumericRegex();
}


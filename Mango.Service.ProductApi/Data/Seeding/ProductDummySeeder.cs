using System.Security.Cryptography;
using System.Text;
using Mango.Service.ProductApi.Models;
using Microsoft.EntityFrameworkCore;

namespace Mango.Service.ProductApi.Data.Seeding;

public sealed record SeedResult(int Fetched, int Inserted, int Skipped, int TotalInDatabase);

/// <summary>
/// Idempotent one-time seeder that populates Mango_Product from DummyJSON.
/// </summary>
public sealed class ProductDummySeeder
{
    private const string FallbackImageUrl = "https://placehold.co/603x403";

    private readonly ApplicationDbContext _dbContext;
    private readonly DummyJsonProductFetcher _fetcher;
    private readonly ProductImageStorage _imageStorage;
    private readonly ILogger<ProductDummySeeder> _logger;

    public ProductDummySeeder(
        ApplicationDbContext dbContext,
        DummyJsonProductFetcher fetcher,
        ProductImageStorage imageStorage,
        ILogger<ProductDummySeeder> logger)
    {
        _dbContext = dbContext;
        _fetcher = fetcher;
        _imageStorage = imageStorage;
        _logger = logger;
    }

    private const int MaxProductThreshold = 100;

    public async Task<SeedResult> SeedAsync(CancellationToken cancellationToken = default)
    {
        if (_dbContext.Database.GetPendingMigrations().Any())
        {
            await _dbContext.Database.MigrateAsync(cancellationToken);
        }

        var existingCount = await _dbContext.Products.CountAsync(cancellationToken);
        if (existingCount > MaxProductThreshold)
        {
            _logger.LogInformation(
                "Skipping product seeding because database already has {ExistingCount} products (> {Threshold}).",
                existingCount, MaxProductThreshold);
            return new SeedResult(0, 0, 0, existingCount);
        }

        var items = await _fetcher.FetchAsync(cancellationToken: cancellationToken);
        var existingNames = (await _dbContext.Products
                .AsNoTracking()
                .Select(p => p.ProductName)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var inserted = 0;
        var skipped = 0;

        foreach (var item in items)
        {
            var title = item.Title?.Trim();
            if (string.IsNullOrWhiteSpace(title) || !existingNames.Add(title))
            {
                skipped++;
                continue;
            }

            var categoryName = CategoryMapper.Map(item.Category);
            var storedImage = await _imageStorage.DownloadAndSaveAsync(
                title,
                item.Thumbnail,
                item.Images,
                cancellationToken);

            var product = new Product
            {
                ProductName = title,
                CategoryName = categoryName,
                Price = GeneratePrice(title),
                Description = GenerateDescription(title, categoryName),
                ImageLocalPath = storedImage?.ImageLocalPath ?? string.Empty,
                ImageUrl = storedImage?.ImageUrl ?? FallbackImageUrl
            };

            _dbContext.Products.Add(product);
            inserted++;
        }

        if (inserted > 0)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var totalInDb = await _dbContext.Products.CountAsync(cancellationToken);
        _logger.LogInformation(
            "Product seeding finished. Fetched: {Fetched}, Inserted: {Inserted}, Skipped: {Skipped}, TotalInDb: {TotalInDb}",
            items.Count, inserted, skipped, totalInDb);

        return new SeedResult(items.Count, inserted, skipped, totalInDb);
    }

    internal static double GeneratePrice(string title)
    {
        // Deterministic price in [10.00, 999.00] to satisfy [Range(1, 1000)] on Product.Price.
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(title));
        var raw = BitConverter.ToUInt32(hash, 0);
        var cents = (raw % 98901) + 1000; // 1000..99900 -> 10.00..999.00
        return Math.Round(cents / 100.0, 2);
    }

    private static string GenerateDescription(string title, string categoryName)
    {
        return $"{title} - {categoryName} product available in our catalog.";
    }
}


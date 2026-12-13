using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace Mango.Service.ProductApi.Data.Seeding;

public sealed record DummyJsonProductItem(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("thumbnail")] string? Thumbnail,
    [property: JsonPropertyName("images")] IReadOnlyList<string>? Images);

internal sealed record DummyJsonProductsResponse(
    [property: JsonPropertyName("products")] IReadOnlyList<DummyJsonProductItem> Products);

/// <summary>
/// Fetches product seed data from the DummyJSON products endpoint.
/// </summary>
public sealed class DummyJsonProductFetcher
{
    public const string DefaultEndpoint =
        "https://dummyjson.com/products?limit=0&select=title,category,thumbnail,images";

    private readonly HttpClient _httpClient;

    public DummyJsonProductFetcher(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<IReadOnlyList<DummyJsonProductItem>> FetchAsync(
        string endpoint = DefaultEndpoint,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetFromJsonAsync<DummyJsonProductsResponse>(
            endpoint,
            cancellationToken);

        return response?.Products ?? [];
    }
}


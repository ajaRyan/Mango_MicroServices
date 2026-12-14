using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Service.ShoppingCartApi.Models.DTO;
using Mango.Service.ShoppingCartApi.Services.IServices;
using Microsoft.Extensions.Caching.Memory;
using Newtonsoft.Json;

namespace Mango.Service.ShoppingCartApi.Services
{
    public class ProductService : IProductService
    {
        private const string ProductsCacheKey = "cart:products:all";
        private static readonly TimeSpan ProductsCacheDuration = TimeSpan.FromSeconds(30);

        private readonly IHttpClientFactory _httpClient;
        private readonly IMemoryCache _cache;
        public ProductService(IHttpClientFactory httpClientFactory, IMemoryCache cache)
        {
            _httpClient = httpClientFactory;
            _cache = cache;
        }

        public async Task<IEnumerable<ProductDto>?> GetProducts(bool forceRefresh = false)
        {
            if (!forceRefresh && _cache.TryGetValue(ProductsCacheKey, out List<ProductDto>? cached) && cached != null)
            {
                return cached;
            }

            try
            {
                var client = _httpClient.CreateClient("ProductAPI");
                var responseMessage = await client.GetAsync("/api/productApi");
                var content = await responseMessage.Content.ReadAsStringAsync();
                if (!responseMessage.IsSuccessStatusCode || string.IsNullOrWhiteSpace(content))
                {
                    return null;
                }
                var response = JsonConvert.DeserializeObject<ResponsesDto>(content);
                if (response is { IsSuccess: true, Result: not null })
                {
                    var products = JsonConvert.DeserializeObject<List<ProductDto>>(Convert.ToString(response.Result)!) ?? new List<ProductDto>();
                    if (products.Count > 0)
                    {
                        _cache.Set(ProductsCacheKey, products, ProductsCacheDuration);
                    }
                    return products;
                }
                return null;
            }
            catch
            {
                return null;
            }
        }
    }
}

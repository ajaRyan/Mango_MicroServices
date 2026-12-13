using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Service.ShoppingCartApi.Models.DTO;
using Mango.Service.ShoppingCartApi.Services.IServices;
using Microsoft.EntityFrameworkCore.Storage.Json;
using Newtonsoft.Json;

namespace Mango.Service.ShoppingCartApi.Services
{
    public class ProductService : IProductService
    {
        private readonly IHttpClientFactory _httpClient;
        public ProductService(IHttpClientFactory httpClientFactory)
        {
            _httpClient = httpClientFactory;
        }

        public async Task<IEnumerable<ProductDto>?> GetProducts()
        {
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
                    return JsonConvert.DeserializeObject<IEnumerable<ProductDto>>(Convert.ToString(response.Result)!) ?? new List<ProductDto>();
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

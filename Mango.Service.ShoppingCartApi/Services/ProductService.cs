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

        public async Task<IEnumerable<ProductDto>> GetProducts()
        {
            var client = _httpClient.CreateClient("ProductAPI");
            var Request = await client.GetAsync("/api/productApi");
            var content = await Request.Content.ReadAsStringAsync();
            var response = JsonConvert.DeserializeObject<ResponsesDto>(content);
            if(response.IsSuccess)
            {
                return JsonConvert.DeserializeObject<IEnumerable<ProductDto>>(Convert.ToString(response.Result));
            }
            return new List<ProductDto>();
        }
    }
}

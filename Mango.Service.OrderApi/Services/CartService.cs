using Mango.Service.OrderApi.Models.Dto;
using Mango.Service.OrderApi.Services.IServices;
using Newtonsoft.Json;

namespace Mango.Service.OrderApi.Services
{
    public class CartService : ICartService
    {
        private readonly IHttpClientFactory _httpClientFactory;

        public CartService(IHttpClientFactory httpClientFactory)
        {
            _httpClientFactory = httpClientFactory;
        }

        public async Task<ShoppingCartDto?> GetCartAsync(string userId)
        {
            var client = _httpClientFactory.CreateClient("ShoppingCartAPI");
            var responseMessage = await client.GetAsync("/api/CartApi/cart/" + Uri.EscapeDataString(userId));
            var content = await responseMessage.Content.ReadAsStringAsync();
            if (!responseMessage.IsSuccessStatusCode || string.IsNullOrWhiteSpace(content))
            {
                return null;
            }
            var response = JsonConvert.DeserializeObject<ResponsesDto>(content);
            if (response is { IsSuccess: true, Result: not null })
            {
                return JsonConvert.DeserializeObject<ShoppingCartDto>(Convert.ToString(response.Result)!);
            }
            return null;
        }

        public async Task<bool> ClearCartAsync()
        {
            try
            {
                var client = _httpClientFactory.CreateClient("ShoppingCartAPI");
                var responseMessage = await client.PostAsync("/api/CartApi/ClearCart", null);
                return responseMessage.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }
    }
}


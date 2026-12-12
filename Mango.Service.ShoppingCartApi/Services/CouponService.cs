using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Service.ShoppingCartApi.Models.DTO;
using Mango.Service.ShoppingCartApi.Services.IServices;
using Newtonsoft.Json;

namespace Mango.Service.ShoppingCartApi.Services
{
    public class CouponService : ICouponService
    {
        private readonly IHttpClientFactory _httpClient;
        public CouponService(IHttpClientFactory httpClient)
        {
            _httpClient = httpClient;
        }

        public async Task<CouponDto> GetCoupon(string code)
        {
            var client = _httpClient.CreateClient("CouponAPI");
            var responseMessage = await client.GetAsync("/api/couponApi/code/" + Uri.EscapeDataString(code));
            var content = await responseMessage.Content.ReadAsStringAsync();
            if (!responseMessage.IsSuccessStatusCode || string.IsNullOrWhiteSpace(content))
            {
                return new();
            }
            ResponsesDto? response = JsonConvert.DeserializeObject<ResponsesDto>(content);
            if (response is { IsSuccess: true, Result: not null })
            {
                return JsonConvert.DeserializeObject<CouponDto>(Convert.ToString(response.Result)!) ?? new();
            }
            return new();
        }
    }
}

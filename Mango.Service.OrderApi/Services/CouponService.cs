using Mango.Service.OrderApi.Models.Dto;
using Mango.Service.OrderApi.Services.IServices;
using Newtonsoft.Json;

namespace Mango.Service.OrderApi.Services
{
    public class CouponService : ICouponService
    {
        private readonly IHttpClientFactory _httpClientFactory;

        public CouponService(IHttpClientFactory httpClientFactory)
        {
            _httpClientFactory = httpClientFactory;
        }

        public async Task<CouponDto?> GetCouponAsync(string code)
        {
            var client = _httpClientFactory.CreateClient("CouponAPI");
            var responseMessage = await client.GetAsync("/api/couponApi/code/" + Uri.EscapeDataString(code));
            var content = await responseMessage.Content.ReadAsStringAsync();
            if (!responseMessage.IsSuccessStatusCode || string.IsNullOrWhiteSpace(content))
            {
                return null;
            }
            var response = JsonConvert.DeserializeObject<ResponsesDto>(content);
            if (response is { IsSuccess: true, Result: not null })
            {
                return JsonConvert.DeserializeObject<CouponDto>(Convert.ToString(response.Result)!);
            }
            return null;
        }
    }
}


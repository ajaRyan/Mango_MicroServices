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
            var Request = await client.GetAsync("/api/couponApi/GetCouponByCode/" + code);
            var content = await Request.Content.ReadAsStringAsync();
            ResponsesDto? response = JsonConvert.DeserializeObject<ResponsesDto>(content);
            if (response.IsSuccess)
            {
                return JsonConvert.DeserializeObject<CouponDto>(Convert.ToString(response.Result));
            }
            return new CouponDto();
        }
    }
}

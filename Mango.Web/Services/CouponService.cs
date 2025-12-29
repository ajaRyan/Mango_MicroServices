using Mango.Web.Models;
using Mango.Web.Services.IServices;
using static Mango.Web.Utility.SD;

namespace Mango.Web.Services
{
    public class CouponService : ICouponService
    {
        private readonly IBaseService _baseServices;
        public CouponService(IBaseService baseServices)
        {
            _baseServices = baseServices;
        }

        public async Task<ResponsesDto?> CreateCouponsAsync(CouponDto couponDto)
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.POST,
                Url = CouponAPIBase + "/api/Coupon",
                Data = couponDto
            });
        }

        public async Task<ResponsesDto?> DeleteCouponsAsync(int Id)
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.DELETE,
                Url = CouponAPIBase + "/api/Coupon/" + Id,
            });
        }

        public async Task<ResponsesDto?> GetAllCouponsAsync()
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.GET,
                Url = CouponAPIBase + "/api/Coupon",
            });
        }

        public async Task<ResponsesDto?> GetCouponByCodeAsync(string couponCode)
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.GET,
                Url = CouponAPIBase + "/api/Coupon/code/" + couponCode,
            });
        }

        public async Task<ResponsesDto?> GetCouponByIdAsync(int id)
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.GET,
                Url = CouponAPIBase + "/api/Coupon/" + id,
            });
        }

        public  async Task<ResponsesDto?> UpdateCouponsAsync(CouponDto couponDto)
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.PUT,
                Url = CouponAPIBase + "/api/Coupon",
                Data = couponDto
            });
        }
    }
}

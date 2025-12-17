using Mango.Service.CouponAPI.Models.DTO;
using Mango.Web.Models;
using Mango.Web.Services.IServices;
using static Mango.Web.Utility.SD;

namespace Mango.Web.Services
{
    public class CouponServeices : ICouponServices
    {
        private readonly IBaseServices _baseServices;
        public CouponServeices(IBaseServices baseServices)
        {
            _baseServices = baseServices;
        }

        public async Task<ResponsesDto?> CreateCouponsAsync(CouponDto couponDto)
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.Post,
                Url = CouponAPIBase + "api/couponApi",
                Data = couponDto
            });
        }

        public async Task<ResponsesDto?> DeleteCouponsAsync(int id)
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.Delete,
                Url = CouponAPIBase + "api/couponApi/Delete/" + id,
            });
        }

        public async Task<ResponsesDto?> GetAllCouponsAsync()
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.Get,
                Url = CouponAPIBase + "api/couponApi",
            });
        }

        public async Task<ResponsesDto?> GetCouponByCodeAsync(string couponCode)
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.Get,
                Url = CouponAPIBase + "api/couponApi/GetCouponByCode/" + couponCode,
            });
        }

        public async Task<ResponsesDto?> GetCouponByIdAsync(int id)
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.Get,
                Url = CouponAPIBase + "api/couponApi/GetById" + id,
            });
        }

        public  async Task<ResponsesDto?> UpdateCouponsAsync(CouponDto couponDto)
        {
            return await _baseServices.SendAsync(new RequestDto()
            {
                ApiType = ApiType.Put,
                Url = CouponAPIBase + "api/couponApi",
                Data = couponDto
            });
        }
    }
}

using Mango.Service.CouponAPI.Models.DTO;
using Mango.Web.Models;

namespace Mango.Web.Services.IServices
{
    public interface ICouponServices
    {
        Task<ResponsesDto?> GetCouponByCodeAsync(string couponCode);
        Task<ResponsesDto?> GetCouponByIdAsync(int id);
        Task<ResponsesDto?> GetAllCouponsAsync();
        Task<ResponsesDto?> CreateCouponsAsync(CouponDto couponDto);
        Task<ResponsesDto?> UpdateCouponsAsync(CouponDto couponDto);
        Task<ResponsesDto?> DeleteCouponsAsync(int id);


    }
}

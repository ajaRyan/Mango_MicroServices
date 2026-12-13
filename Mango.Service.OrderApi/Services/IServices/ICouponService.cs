using Mango.Service.OrderApi.Models.Dto;

namespace Mango.Service.OrderApi.Services.IServices
{
    public interface ICouponService
    {
        Task<CouponDto?> GetCouponAsync(string code);
    }
}


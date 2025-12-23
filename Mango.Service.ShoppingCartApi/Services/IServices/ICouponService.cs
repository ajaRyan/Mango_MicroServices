using Mango.Service.ShoppingCartApi.Models.DTO;

namespace Mango.Service.ShoppingCartApi.Services.IServices
{
    public interface ICouponService
    {
        Task<CouponDto> GetCoupon(string code);
    }
}

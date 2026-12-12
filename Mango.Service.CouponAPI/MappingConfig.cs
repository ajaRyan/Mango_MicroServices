using Mango.Service.CouponAPI.Models;
using Mango.Service.CouponAPI.Models.DTO;

namespace Mango.Service.CouponAPI
{
    public static class CouponMapper
    {
        public static CouponDto ToDto(this Coupon coupon) => new()
        {
            CouponId = coupon.CouponId,
            CouponCode = coupon.CouponCode,
            DiscountAmount = coupon.DiscountAmount,
            MinDiscount = coupon.MinDiscount
        };

        public static Coupon ToEntity(this CouponDto dto) => new()
        {
            CouponId = dto.CouponId,
            CouponCode = dto.CouponCode,
            DiscountAmount = dto.DiscountAmount,
            MinDiscount = dto.MinDiscount
        };
    }
}

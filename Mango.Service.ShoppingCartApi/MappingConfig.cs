using Mango.Service.ShoppingCartApi.Models;
using Mango.Service.ShoppingCartApi.Models.Dto;

namespace Mango.Service.ShoppingCartApi
{
    public static class CartMapper
    {
        public static CartHeaderDto ToDto(this CartHeader header) => new()
        {
            CartHeaderId = header.CartHeaderId,
            UserId = header.UserId,
            CouponCode = header.CouponCode,
            Discount = header.Discount,
            CartTotal = header.CartTotal
        };

        public static CartHeader ToEntity(this CartHeaderDto dto) => new()
        {
            CartHeaderId = dto.CartHeaderId,
            UserId = dto.UserId,
            CouponCode = dto.CouponCode,
            Discount = dto.Discount,
            CartTotal = dto.CartTotal
        };

        public static CartDetailsDto ToDto(this CartDetails details) => new()
        {
            CartDetailsId = details.CartDetailsId,
            CartHeaderId = details.CartHeaderId,
            ProductId = details.ProductId,
            Count = details.Count,
            Product = details.Product
        };

        public static CartDetails ToEntity(this CartDetailsDto dto) => new()
        {
            CartDetailsId = dto.CartDetailsId,
            CartHeaderId = dto.CartHeaderId,
            ProductId = dto.ProductId,
            Count = dto.Count
        };
    }
}

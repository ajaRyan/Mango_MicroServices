using Mango.Service.OrderApi.Models;
using Mango.Service.OrderApi.Models.Dto;

namespace Mango.Service.OrderApi
{
    public static class OrderMapper
    {
        public static OrderHeaderDto ToOrderHeaderDto(this CartHeaderDto cartHeader) => new()
        {
            UserId = cartHeader.UserId,
            CouponCode = cartHeader.CouponCode,
            Discount = cartHeader.Discount,
            OrderTotal = cartHeader.CartTotal,
            Name = cartHeader.Name,
            Phone = cartHeader.Phone,
            Email = cartHeader.Email
        };

        public static OrderDetailsDto ToOrderDetailsDto(this CartDetailsDto cartDetail) => new()
        {
            ProductId = cartDetail.ProductId,
            Count = cartDetail.Count,
            ProductName = cartDetail.Product?.ProductName ?? string.Empty,
            ProductPrice = cartDetail.Product?.Price ?? 0,
            Product = cartDetail.Product
        };

        public static OrderHeaderDto ToDto(this OrderHeader header) => new()
        {
            OrderHeaderId = header.OrderHeaderId,
            UserId = header.UserId,
            CouponCode = header.CouponCode,
            Discount = header.Discount,
            OrderTotal = header.OrderTotal,
            Name = header.Name,
            Phone = header.Phone,
            Email = header.Email,
            OrderTime = header.OrderTime,
            Status = header.Status,
            PaymentIntentId = header.PaymentIntentId,
            StripeSessionId = header.StripeSessionId,
            OrderDetails = header.OrderDetails?.Select(d => d.ToDto()).ToList() ?? []
        };

        public static OrderHeader ToEntity(this OrderHeaderDto dto) => new()
        {
            OrderHeaderId = dto.OrderHeaderId,
            UserId = dto.UserId,
            CouponCode = dto.CouponCode,
            Discount = dto.Discount,
            OrderTotal = dto.OrderTotal,
            Name = dto.Name,
            Phone = dto.Phone,
            Email = dto.Email,
            OrderTime = dto.OrderTime,
            Status = dto.Status,
            PaymentIntentId = dto.PaymentIntentId,
            StripeSessionId = dto.StripeSessionId,
            OrderDetails = dto.OrderDetails?.Select(d => d.ToEntity()).ToList() ?? []
        };

        public static OrderDetailsDto ToDto(this OrderDetails detail) => new()
        {
            OrderDetailId = detail.OrderDetailId,
            OrderHeaderId = detail.OrderHeaderId,
            ProductId = detail.ProductId,
            Product = detail.Product,
            Count = detail.Count,
            ProductName = detail.ProductName,
            ProductPrice = detail.ProductPrice
        };

        public static OrderDetails ToEntity(this OrderDetailsDto dto) => new()
        {
            OrderDetailId = dto.OrderDetailId,
            OrderHeaderId = dto.OrderHeaderId,
            ProductId = dto.ProductId,
            Count = dto.Count,
            ProductName = dto.ProductName,
            ProductPrice = dto.ProductPrice
        };
    }
}

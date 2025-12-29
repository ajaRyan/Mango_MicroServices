using System.ComponentModel.DataAnnotations;

namespace Mango.Service.ShoppingCartApi.Models.DTO
{
    public class CouponDto
    {
        public int CouponId { get; set; } 
        public string CouponCode { get; set; } = string.Empty;
        public double DiscountAmount { get; set; }
        public int MinDiscount { get; set; }
    }
}

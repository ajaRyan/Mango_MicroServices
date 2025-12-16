using System.ComponentModel.DataAnnotations;

namespace Mango.Service.CouponAPI.Models.DTO
{
    public class CouponDto
    {
        [Key]
        public int CouponId { get; set; }
        [Required]
        public string CouponCode { get; set; }
        [Required]
        public double DiscountAmount { get; set; }
        public int MinDiscount { get; set; }
    }
}

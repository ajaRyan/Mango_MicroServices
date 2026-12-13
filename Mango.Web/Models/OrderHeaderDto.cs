namespace Mango.Web.Models
{
    public class OrderHeaderDto
    {
        public int OrderHeaderId { get; set; }
        public string? UserId { get; set; } = "N/A";
        public string? CouponCode { get; set; } = "N/A";
        public double Discount { get; set; }
        public double OrderTotal { get; set; }

        public string? Name { get; set; } = "N/A";

        public string? Phone { get; set; } = "N/A";

        public string? Email { get; set; } = "N/A";
        public DateTime OrderTime { get; set; }
        public string? Status { get; set; } = "N/A";
        public string? PaymentIntentId { get; set; } = "N/A";
        public string? StripeSessionId { get; set; } = "N/A";
        public IEnumerable<OrderDetailsDto> OrderDetails { get; set; } = new List<OrderDetailsDto>();
    }
}

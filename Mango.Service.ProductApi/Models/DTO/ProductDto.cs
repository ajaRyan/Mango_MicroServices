using System.ComponentModel.DataAnnotations;

namespace Mango.Service.ProductApi.Models.DTO
{
    public class ProductDto
    {
        public int ProductId { get; set; }
        public string ProductName { get; set; } = "N/A";
        public double Price { get; set; }
        public string Description { get; set; } = "N/A";
        public string CategoryName { get; set; } = "N/A";
        public string? ImageUrl { get; set; } = "N/A";
        public string? ImageLocalPath { get; set; } = "N/A";
        public IFormFile? Image { get; set; }
    }
}

using System.ComponentModel.DataAnnotations;

namespace Mango.Service.EmailApi.Models.Dto
{
    public class ProductDto
    {
        public int ProductId { get; set; } 
        public string ProductName { get; set; } = "N/A";
        public double Price { get; set; }
        public string Description { get; set; } = "N/A";
        public string CategoryName { get; set; } = "N/A";
        public string? ImageUrl { get; set; }   = "N/A";
        public string? ImageLocalPath { get; set; } = "N/A";

        [Range(1,100)]
        public int Count { get; set; } = 1;
        public IFormFile? Image { get; set; }

    }
}

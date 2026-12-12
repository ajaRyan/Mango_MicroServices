using Mango.Service.ProductApi.Models;
using Mango.Service.ProductApi.Models.DTO;

namespace Mango.Service.ProductApi
{
    public static class ProductMapper
    {
        public static ProductDto ToDto(this Product product) => new()
        {
            ProductId = product.ProductId,
            ProductName = product.ProductName,
            Price = product.Price,
            Description = product.Description,
            CategoryName = product.CategoryName,
            ImageUrl = product.ImageUrl,
            ImageLocalPath = product.ImageLocalPath
        };

        public static Product ToEntity(this ProductDto dto) => new()
        {
            ProductId = dto.ProductId,
            ProductName = dto.ProductName,
            Price = dto.Price,
            Description = dto.Description,
            CategoryName = dto.CategoryName,
            ImageUrl = dto.ImageUrl,
            ImageLocalPath = dto.ImageLocalPath
        };
    }
}

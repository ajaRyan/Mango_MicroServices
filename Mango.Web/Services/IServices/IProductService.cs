using Mango.Web.Models;

namespace Mango.Web.Services.IServices
{
    public interface IProductService
    {
        Task<ResponsesDto?> GetProductByNameAsync(string productName);
        Task<ResponsesDto?> GetProductByIdAsync(int id);
        Task<ResponsesDto?> GetAllProductsAsync();
        Task<ResponsesDto?> CreateProductsAsync(ProductDto productDto);
        Task<ResponsesDto?> UpdateProductsAsync(ProductDto productDto);
        Task<ResponsesDto?> DeleteProductsAsync(int id);
    }
}

using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;

namespace Mango.Web.Services
{
    public class ProductService : IProductService
    {
        private readonly IBaseService _baseServices;
        public ProductService(IBaseService baseServices)
        {
            _baseServices = baseServices;
        }

        public async Task<ResponsesDto?> CreateProductsAsync(ProductDto productDto)
        {
            return await _baseServices.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.POST,
                Data = productDto,
                Url = SD.ProductAPIBase + "/api/productApi",
                ContentType = SD.ContentType.MultipartFormData
            });
        }

        public async Task<ResponsesDto?> DeleteProductsAsync(int id)
        {
            return await _baseServices.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.DELETE,
                Url = SD.ProductAPIBase + "/api/productApi/" + id
            });
        }

        public async Task<ResponsesDto?> GetAllProductsAsync()
        {
            return await _baseServices.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.GET,
                Url = SD.ProductAPIBase + "/api/productApi"
            });
        }

        public async Task<ResponsesDto?> GetProductByIdAsync(int id)
        {
            return await _baseServices.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.GET,
                Data = id,
                Url = SD.ProductAPIBase + "/api/productApi/GetById/" + id
            });
        }

        public async Task<ResponsesDto?> GetProductByNameAsync(string productName)
        {
            return await _baseServices.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.GET,
                Data = productName,
                Url = SD.ProductAPIBase + "/api/productApi/GetByName/" + productName
            });
        }

        public async Task<ResponsesDto?> UpdateProductsAsync(ProductDto productDto)
        {
            return await _baseServices.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.PUT,
                Data = productDto,
                Url = SD.ProductAPIBase + "/api/productApi",
                ContentType = SD.ContentType.MultipartFormData
            });
        }
    }
}



using Mango.Service.OrderApi.Models.Dto;

namespace Mango.Service.OrderApi.Services.IServices
{
    public interface IProductService
    {
         Task<IEnumerable<ProductDto>> GetProducts(bool forceRefresh = false);
    }
}

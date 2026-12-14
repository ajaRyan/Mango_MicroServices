using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Service.ShoppingCartApi.Models.DTO;

namespace Mango.Service.ShoppingCartApi.Services.IServices
{
    public interface IProductService
    {
         Task<IEnumerable<ProductDto>?> GetProducts(bool forceRefresh = false);
    }
}

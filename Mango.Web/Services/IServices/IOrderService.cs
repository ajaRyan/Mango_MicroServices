using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Web.Models;

namespace Mango.Web.Services.IServices
{
    public interface IOrderService
    {
        Task<ResponsesDto?> CreateOrder (ShoppingCartDto cartDto);
    }
}

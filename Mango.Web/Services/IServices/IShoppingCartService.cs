using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Web.Models;

namespace Mango.Web.Services.IServices
{
    public interface IShoppingCartService
    {
        Task<ResponsesDto?> GetCartByUserIdAsync(string userId);
        Task<ResponsesDto?> UpSertAsync(ShoppingCartDto shoppingCartDto);
        Task<ResponsesDto?> RemoveFromCartAsync(int cartDetailsDto);
        Task<ResponsesDto?> ApplyCouponAsync(ShoppingCartDto shoppingCartDto);
        Task<ResponsesDto?> RemoveCouponAsync(ShoppingCartDto shoppingCartDto);
        Task<ResponsesDto?> UpdateQuantityAsync(int cartDetailsId, int count);



    }
}

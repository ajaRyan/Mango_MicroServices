using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using static Mango.Web.Utility.SD;

namespace Mango.Web.Services
{
    public class ShoppingCartService : IShoppingCartService
    {
        private readonly IBaseService _baseService;
        public ShoppingCartService(IBaseService baseService)
        {
            _baseService = baseService;
        }

        public async Task<ResponsesDto?> ApplyCouponAsync(ShoppingCartDto shoppingCartDto)
        {
            return await _baseService.SendAsync(new RequestDto()
            {
                ApiType = ApiType.POST,
                Data = shoppingCartDto,
                Url = SD.ShoppingCartApiBase + "/api/cart/ApplyCoupon"
            });
        }

        public async Task<ResponsesDto?> GetCartByUserIdAsync(string userId)
        {
            return await _baseService.SendAsync(new RequestDto()
            {
                ApiType = ApiType.GET,
                Url = SD.ShoppingCartApiBase + "/api/cart/" + userId
            });
        
        }

        public async Task<ResponsesDto?> RemoveCouponAsync(ShoppingCartDto shoppingCartDto)
        {
            return await _baseService.SendAsync(new RequestDto()
            {
                ApiType = ApiType.POST,
                Data = shoppingCartDto,
                Url = SD.ShoppingCartApiBase + "/api/Cart/RemoveCoupon"
            });
        }

        public async Task<ResponsesDto?> RemoveFromCartAsync(int cartDetailsId)
        {
            return await _baseService.SendAsync(new RequestDto()
            {
                ApiType = ApiType.POST,
                    Url = SD.ShoppingCartApiBase + "/api/cart/RemoveCart/" + cartDetailsId
            });
        }

        public async Task<ResponsesDto?> UpSertAsync(ShoppingCartDto shoppingCartDto)
        {
            return await _baseService.SendAsync(new RequestDto()
            {
                ApiType = ApiType.POST,
                Url = SD.ShoppingCartApiBase + "/api/cart/CartUpsert",
                Data = shoppingCartDto
            });
        }

        public async Task<ResponsesDto?> UpdateQuantityAsync(int cartDetailsId, int count)
        {
            return await _baseService.SendAsync(new RequestDto()
            {
                ApiType = ApiType.POST,
                Url = SD.ShoppingCartApiBase + "/api/Cart/UpdateQuantity",
                Data = new CartDetailsDto
                {
                    CartDetailsId = cartDetailsId,
                    Count = count
                }
            });
        }
    }
}

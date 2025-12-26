using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Web.Models;

namespace Mango.Web.Services.IServices
{
    public interface IOrderService
    {
        Task<ResponsesDto?> CreateOrder (ShoppingCartDto cartDto);
        Task<ResponsesDto?> CreateStripeSession (StripeRequestDto stripeRequestDto);
        Task<ResponsesDto?> ValidateStripeSession(int orderHeaderId);

    }
}

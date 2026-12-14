using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Web.Models;

namespace Mango.Web.Services.IServices
{
    public interface IOrderService
    {
        Task<ResponsesDto?> GetAllOrderAsync (string userId);
        Task<ResponsesDto?> GetOrderAsync (int orderId);
        Task<ResponsesDto?> CreateOrderAsync (ShoppingCartDto cartDto);
        Task<ResponsesDto?> CreateStripeSessionAsync (StripeRequestDto stripeRequestDto);
        Task<ResponsesDto?> ValidateStripeSessionAsync(int orderHeaderId);
        Task<ResponsesDto?> UpdateOrderStatusAsync(int orderId, string status);
        Task<ResponsesDto?> CancelUnpaidOrderAsync(int orderId);

    }
}

using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using System.Net.NetworkInformation;

namespace Mango.Web.Services
{
    public class OrderService : IOrderService
    {
        private readonly IBaseService _baseService;
        public OrderService(IBaseService baseService)
        {
            _baseService = baseService;
        }

        public Task<ResponsesDto?> CreateOrderAsync(ShoppingCartDto cartDto)
        {
            return _baseService.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.POST,
                Data = cartDto,
                Url = SD.OrderAPIBase + "/api/orderApi/CreateOrder"
            });
        }

        public Task<ResponsesDto?> CreateStripeSessionAsync(StripeRequestDto stripeRequestDto)
        {
            return _baseService.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.POST,
                Data = stripeRequestDto,
                Url = SD.OrderAPIBase + "/api/orderApi/CreateStripeSession"
            });
        }

        public Task<ResponsesDto?> GetAllOrderAsync(string userId)
        {
            return _baseService.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.GET,
                Url = SD.OrderAPIBase + "/api/orderApi/GetOrders/" + userId
            });
        }

        public Task<ResponsesDto?> GetOrderAsync(int orderId)
        {
            return _baseService.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.GET,
                Url = SD.OrderAPIBase + "/api/orderApi/GetOrder/" + orderId
            });
        }

        public Task<ResponsesDto?> UpdateOrderStatusAsync(int orderId, string status)
        {
            return _baseService.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.POST,
                Data = status,
                Url = SD.OrderAPIBase + "/api/orderApi/UpdateOrderStatus/" + orderId
            });
        }

        public Task<ResponsesDto?> ValidateStripeSessionAsync(int orderHeaderId)
        {
            return _baseService.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.POST,
                Url = SD.OrderAPIBase + "/api/orderApi/ValidateStripeSession/" + orderHeaderId
            });
        }
    }
}

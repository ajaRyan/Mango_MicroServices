using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;

namespace Mango.Web.Services
{
    public class OrderService : IOrderService
    {
        private readonly IBaseService _baseService;
        public OrderService(IBaseService baseService)
        {
            _baseService = baseService;
        }

        public Task<ResponsesDto?> CreateOrder(ShoppingCartDto cartDto)
        {
            return _baseService.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.POST,
                Data = cartDto,
                Url = SD.OrderAPIBase + "/api/orderApi/CreateOrder"
            });
        }

        public Task<ResponsesDto?> CreateStripeSession(StripeRequestDto stripeRequestDto)
        {
            return _baseService.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.POST,
                Data = stripeRequestDto,
                Url = SD.OrderAPIBase + "/api/orderApi/CreateStripeSession"
            });
        }

        public Task<ResponsesDto?> ValidateStripeSession(int orderHeaderId)
        {
            return _baseService.SendAsync(new RequestDto
            {
                ApiType = SD.ApiType.POST,
                Url = SD.OrderAPIBase + "/api/orderApi/ValidateStripeSession/" + orderHeaderId
            });
        }
    }
}

using Mango.Service.OrderApi.Models.Dto;

namespace Mango.Service.OrderApi.Services.IServices
{
    public interface ICartService
    {
        Task<ShoppingCartDto?> GetCartAsync(string userId);
        Task<bool> ClearCartAsync();
        Task<bool> RemoveCartItemsAsync(IEnumerable<int> cartDetailsIds);
    }
}


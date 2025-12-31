using Mango.Service.EmailApi.Models.Dto;

namespace Mango.Service.EmailApi.Services
{
    public interface IEmailService
    {
        Task EmailCartLog(ShoppingCartDto cartDto);

    }
}
